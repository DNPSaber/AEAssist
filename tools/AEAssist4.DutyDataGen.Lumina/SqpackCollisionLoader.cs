using System.Numerics;
using Lumina;
using Lumina.Data;
using Lumina.Data.Files;
using Lumina.Data.Parsing.Layer;
using Lumina.Excel.Sheets;

namespace AEAssist4.DutyDataGen.Lumina;

/// <summary>单个副本的静态碰撞加载元数据。</summary>
internal sealed record CollisionLoadSummary(
    uint TerritoryId,
    string BgPath,
    string LevelDir,
    string ZoneDir,
    bool HasListPcb,
    bool HasTerrainTera,
    bool UsedTrilistFallback,
    int TerrainTileCount,
    int TerrainPlateCount,
    int LoadedLgbCount,
    int ScannedSgbCount,
    int BgReplaceInstanceCount,
    int BgBoxOnlyInstanceCount,
    int UniqueAssetPcbCount,
    int PushOutBoxCount,
    int ActiveStaticPushOutBoxCount,
    int TriangleCount,
    int WaterTriangleCount,
    int DynamicSgbTriangleCount,
    int BadOffsets,
    List<string> Warnings);

/// <summary>从关卡 LGB 提取的复活起点环、入口捷径水晶与出生/出口标记（零 Lumina 类型依赖，供贴地与团灭恢复审计复用）。</summary>
internal sealed record TerritoryRecoveryMarkers(
    List<Vector3> StartRings,
    List<Vector3> EntranceShortcuts,
    List<Vector3> SpawnPopRanges,
    List<Vector3> ExitPoints);

/// <summary>单个副本加载完成后的完整碰撞世界与摘要。</summary>
internal sealed record LoadedCollisionWorld(
    SpatialCollisionWorld World,
    CollisionLoadSummary Summary,
    TerritoryRecoveryMarkers? RecoveryMarkers = null);

/// <summary>
/// 从 FFXIV sqpack 提取单个 TerritoryId 的全量静态碰撞数据（list.pcb/tr*.pcb、terrain.tera、LGB 与递归 SGB）。
/// </summary>
internal sealed class SqpackCollisionLoader
{
    private const int DefaultMaxSgbDepth = 4;

    private readonly GameData _gameData;
    private readonly Dictionary<string, SgbFile?> _sgbCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, byte[]?> _rawPcbCache = new(StringComparer.OrdinalIgnoreCase);

    public SqpackCollisionLoader(GameData gameData)
    {
        _gameData = gameData;
    }

    /// <summary>加载指定 TerritoryId 的全量静态碰撞世界。</summary>
    public LoadedCollisionWorld LoadTerritory(uint territoryId, int maxSgbDepth = DefaultMaxSgbDepth)
    {
        var terrSheet = _gameData.GetExcelSheet<TerritoryType>()
            ?? throw new InvalidOperationException("Failed to load TerritoryType sheet.");
        if (!terrSheet.TryGetRow(territoryId, out var terr))
            throw new ArgumentException($"TerritoryType row {territoryId} not found.");

        var bgPath = terr.Bg.ToString();
        if (string.IsNullOrWhiteSpace(bgPath))
            throw new InvalidOperationException($"TerritoryType {territoryId} has empty Bg path.");

        var levelDir = StripLastSegment(bgPath);
        var zoneDir = StripLastSegment(levelDir);

        var triangles = new List<CollisionTriangle>(65536);
        var sources = new List<string>(256);
        var sourceIds = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var pushOutBoxes = new List<CollisionBoxVolume>(64);
        var warnings = new List<string>();
        var stats = new PcbParseStats();

        int GetSourceId(string name)
        {
            if (sourceIds.TryGetValue(name, out var id))
                return id;
            id = sources.Count;
            sources.Add(name);
            sourceIds[name] = id;
            return id;
        }

        // 1. bg/{zoneDir}/collision/list.pcb + tr*.pcb (and trilist.pcb fallback)
        var hasListPcb = false;
        var usedTrilistFallback = false;
        var terrainTileCount = 0;

        var listPath = $"bg/{zoneDir}/collision/list.pcb";
        var trilistPath = $"bg/{zoneDir}/collision/trilist.pcb";
        byte[]? listBytes = TryReadBytes(listPath);
        if (listBytes is not null)
        {
            hasListPcb = true;
        }
        else if ((listBytes = TryReadBytes(trilistPath)) is not null)
        {
            hasListPcb = true;
            usedTrilistFallback = true;
        }

        if (listBytes is not null)
        {
            var entries = PcbCollisionParser.ParseListPcb(listBytes);
            foreach (var entry in entries)
            {
                var trPath = $"bg/{zoneDir}/collision/tr{entry.Id:D4}.pcb";
                var trBytes = TryReadBytes(trPath);
                if (trBytes is null)
                    continue;

                terrainTileCount++;
                var srcId = GetSourceId($"tr{entry.Id:D4}.pcb");
                PcbCollisionParser.ParseResourcePcb(trBytes, Matrix4x4.Identity, srcId, isDynamicSgb: false, triangles, stats);
            }
        }

        // 2. bg/{zoneDir}/bgplate/terrain.tera (metadata + defensive plate .pcb check)
        var hasTerrainTera = false;
        var terrainPlateCount = 0;
        var teraPath = $"bg/{zoneDir}/bgplate/terrain.tera";
        var teraBytes = TryReadBytes(teraPath);
        if (teraBytes is not null)
        {
            var info = PcbCollisionParser.ParseTerrainTera(teraBytes);
            if (info is not null)
            {
                hasTerrainTera = true;
                terrainPlateCount = info.Plates.Length;
                for (var i = 0; i < info.Plates.Length; i++)
                {
                    var platePcbPath = $"bg/{zoneDir}/bgplate/{i:D4}.pcb";
                    var plateBytes = TryReadBytesCached(platePcbPath);
                    if (plateBytes is null)
                        continue;

                    var srcId = GetSourceId($"bgplate/{i:D4}.pcb");
                    PcbCollisionParser.ParseResourcePcb(plateBytes, Matrix4x4.Identity, srcId, isDynamicSgb: false, triangles, stats);
                }
            }
        }

        // 3. bg/{levelDir}/bg.lgb, planmap.lgb, planevent.lgb + recursive SGBs
        var loadedLgbCount = 0;
        var scannedSgbs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var activeSgbStack = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var uniqueAssetPcbs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var bgReplaceCount = 0;
        var bgBoxOnlyCount = 0;
        var startRings = new List<Vector3>();
        var entranceShortcuts = new List<Vector3>();
        var spawnPopRanges = new List<Vector3>();
        var exitPoints = new List<Vector3>();

        string[] lgbNames = ["bg.lgb", "planmap.lgb", "planevent.lgb", "planlive.lgb"];
        foreach (var lgbName in lgbNames)
        {
            var isPlanLgb = string.Equals(lgbName, "planmap.lgb", StringComparison.OrdinalIgnoreCase)
                || string.Equals(lgbName, "planevent.lgb", StringComparison.OrdinalIgnoreCase);
            var lgbPath = $"bg/{levelDir}/{lgbName}";
            if (!_gameData.FileExists(lgbPath))
                continue;

            LgbFile? lgb;
            try
            {
                lgb = _gameData.GetFile<LgbFile>(lgbPath);
            }
            catch (Exception ex)
            {
                warnings.Add($"Failed to load {lgbPath}: {ex.Message}");
                continue;
            }
            if (lgb is null)
                continue;

            loadedLgbCount++;
            foreach (var layer in lgb.Layers)
            {
                var layerName = layer.Name ?? string.Empty;
                var layerIsDynamicBox = IsDynamicBoxLayerOrName(layerName, string.Empty);
                foreach (var obj in layer.InstanceObjects)
                {
                    if (isPlanLgb)
                    {
                        var topPos = Program.ToSys(obj.Transform.Translation);
                        if (Program.IsFinite(topPos))
                        {
                            if (obj.AssetType == LayerEntryType.PopRange)
                            {
                                spawnPopRanges.Add(topPos);
                            }
                            else if (obj.AssetType == LayerEntryType.EventObject
                                && obj.Object is LayerCommon.EventInstanceObject eio)
                            {
                                var baseId = eio.ParentData.BaseId;
                                if (baseId == Program.StartRingEObjId)
                                    startRings.Add(topPos);
                                else if (baseId == Program.ShortcutEObjId)
                                    entranceShortcuts.Add(topPos);
                                else if (baseId == Program.ExitPointEObjId)
                                    exitPoints.Add(topPos);
                            }
                        }
                    }

                    WalkInstanceObject(
                        lgbName,
                        layerName,
                        obj,
                        Matrix4x4.Identity,
                        isControllableSgb: false,
                        isDynamicBoxContext: layerIsDynamicBox,
                        depth: 0,
                        maxSgbDepth,
                        scannedSgbs,
                        activeSgbStack,
                        uniqueAssetPcbs,
                        GetSourceId,
                        triangles,
                        pushOutBoxes,
                        stats,
                        warnings,
                        ref bgReplaceCount,
                        ref bgBoxOnlyCount);
                }
            }
        }

        if (stats.BadOffsets > 0)
            warnings.Add($"PCB parser encountered {stats.BadOffsets} bad/out-of-bounds offset(s).");

        var world = new SpatialCollisionWorld(triangles, sources, pushOutBoxes);

        var waterCount = 0;
        var dynCount = 0;
        for (var i = 0; i < triangles.Count; i++)
        {
            if (triangles[i].IsWater) waterCount++;
            if (triangles[i].IsDynamicSgb) dynCount++;
        }

        var activeStaticPushOut = pushOutBoxes.Count(static b => b.PushPlayerOut && b.Enabled && !b.IsControllableSgb);

        var summary = new CollisionLoadSummary(
            TerritoryId: territoryId,
            BgPath: bgPath,
            LevelDir: levelDir,
            ZoneDir: zoneDir,
            HasListPcb: hasListPcb,
            HasTerrainTera: hasTerrainTera,
            UsedTrilistFallback: usedTrilistFallback,
            TerrainTileCount: terrainTileCount,
            TerrainPlateCount: terrainPlateCount,
            LoadedLgbCount: loadedLgbCount,
            ScannedSgbCount: scannedSgbs.Count,
            BgReplaceInstanceCount: bgReplaceCount,
            BgBoxOnlyInstanceCount: bgBoxOnlyCount,
            UniqueAssetPcbCount: uniqueAssetPcbs.Count,
            PushOutBoxCount: pushOutBoxes.Count,
            ActiveStaticPushOutBoxCount: activeStaticPushOut,
            TriangleCount: triangles.Count,
            WaterTriangleCount: waterCount,
            DynamicSgbTriangleCount: dynCount,
            BadOffsets: stats.BadOffsets,
            Warnings: warnings);

        var markers = new TerritoryRecoveryMarkers(startRings, entranceShortcuts, spawnPopRanges, exitPoints);
        return new LoadedCollisionWorld(world, summary, markers);
    }

    private void WalkInstanceObject(
        string sourceLgb,
        string layerName,
        LayerCommon.InstanceObject obj,
        Matrix4x4 parentWorld,
        bool isControllableSgb,
        bool isDynamicBoxContext,
        int depth,
        int maxSgbDepth,
        HashSet<string> scannedSgbs,
        HashSet<string> activeSgbStack,
        HashSet<string> uniqueAssetPcbs,
        Func<string, int> getSourceId,
        List<CollisionTriangle> triangles,
        List<CollisionBoxVolume> pushOutBoxes,
        PcbParseStats stats,
        List<string> warnings,
        ref int bgReplaceCount,
        ref int bgBoxOnlyCount)
    {
        var t = Program.ToSys(obj.Transform.Translation);
        var r = Program.ToSys(obj.Transform.Rotation);
        var s = Program.ToSys(obj.Transform.Scale);
        if (!Program.IsFinite(t) || !Program.IsFinite(r) || !Program.IsFinite(s))
            return;

        var world = PcbCollisionParser.BuildTransformMatrix(t, r, s) * parentWorld;

        switch (obj.Object)
        {
            case LayerCommon.BGInstanceObject bg:
            {
                var colType = (int)bg.CollisionType;
                if (colType == 1) // ModelCollisionType.Replace
                {
                    bgReplaceCount++;
                    var pcbPath = bg.CollisionAssetPath;
                    if (!string.IsNullOrWhiteSpace(pcbPath))
                    {
                        var bytes = TryReadBytesCached(pcbPath);
                        if (bytes is not null)
                        {
                            uniqueAssetPcbs.Add(pcbPath);
                            var fileName = Path.GetFileName(pcbPath);
                            var srcId = getSourceId(fileName);
                            var dyn = isControllableSgb || IsDynamicMeshAssetPath(pcbPath);
                            PcbCollisionParser.ParseResourcePcb(bytes, world, srcId, dyn, triangles, stats);
                        }
                    }
                }
                else if (colType == 2) // ModelCollisionType.Box
                {
                    bgBoxOnlyCount++;
                }
                break;
            }

            case LayerCommon.CollisionBoxInstanceObject cb:
            {
                // Ignore corrupt cb.CollisionAssetPath per verified collision-spec.md.
                if (cb.PushPlayerOut == 0)
                    break;

                if (Matrix4x4.Invert(world, out var worldToLocal))
                {
                    var shape = cb.ParentData.TriggerBoxShape.ToString();
                    var enabled = cb.ParentData.Enabled != 0;
                    var worldCenter = new Vector3(world.M41, world.M42, world.M43);
                    var worldScale = new Vector3(
                        new Vector3(world.M11, world.M12, world.M13).Length(),
                        new Vector3(world.M21, world.M22, world.M23).Length(),
                        new Vector3(world.M31, world.M32, world.M33).Length());
                    var dynBox = isControllableSgb || isDynamicBoxContext || IsDynamicBoxLayerOrName(layerName, obj.Name ?? string.Empty);

                    pushOutBoxes.Add(new CollisionBoxVolume(
                        Source: sourceLgb,
                        LayerName: layerName,
                        Name: obj.Name ?? string.Empty,
                        InstanceId: obj.InstanceId,
                        Shape: shape,
                        PushPlayerOut: true,
                        Enabled: enabled,
                        IsControllableSgb: dynBox,
                        WorldCenter: worldCenter,
                        Scale: worldScale,
                        WorldToLocal: worldToLocal));

                    // Dawntrail dungeons (e.g. d05origenics) use wide, flat static PushPlayerOut Box slabs as walkable floors.
                    if (enabled && !dynBox
                        && shape.Contains("Box", StringComparison.OrdinalIgnoreCase)
                        && worldScale.X >= 8f && worldScale.Z >= 8f && worldScale.Y <= 2.5f)
                    {
                        AddFloorSlabTopTriangles(world, getSourceId($"cbox:{layerName}#{obj.InstanceId}"), triangles);
                    }
                }
                break;
            }

            case LayerCommon.SharedGroupInstanceObject sg:
            {
                var sgPath = sg.AssetPath;
                if (string.IsNullOrWhiteSpace(sgPath) || depth >= maxSgbDepth)
                    break;
                if (!activeSgbStack.Add(sgPath))
                    break;

                try
                {
                    scannedSgbs.Add(sgPath);
                    var sgb = LoadSgbCached(sgPath, warnings);
                    if (sgb is null)
                        break;

                    var controllable = isControllableSgb
                        || sg.IsCollisionControllableWithoutEObj != 0
                        || IsDynamicMeshAssetPath(sgPath);
                    var dynBoxCtx = isDynamicBoxContext
                        || controllable
                        || IsDynamicBoxLayerOrName(layerName, obj.Name ?? string.Empty)
                        || IsDynamicBoxLayerOrName(sgPath, string.Empty);

                    foreach (var group in sgb.LayerGroups)
                    {
                        foreach (var subLayer in group.Layers)
                        {
                            var subLayerName = string.IsNullOrEmpty(subLayer.Name) ? layerName : subLayer.Name;
                            foreach (var subObj in subLayer.InstanceObjects)
                            {
                                WalkInstanceObject(
                                    sourceLgb,
                                    subLayerName,
                                    subObj,
                                    world,
                                    controllable,
                                    dynBoxCtx,
                                    depth + 1,
                                    maxSgbDepth,
                                    scannedSgbs,
                                    activeSgbStack,
                                    uniqueAssetPcbs,
                                    getSourceId,
                                    triangles,
                                    pushOutBoxes,
                                    stats,
                                    warnings,
                                    ref bgReplaceCount,
                                    ref bgBoxOnlyCount);
                            }
                        }
                    }
                }
                finally
                {
                    activeSgbStack.Remove(sgPath);
                }
                break;
            }
        }
    }

    private static void AddFloorSlabTopTriangles(Matrix4x4 world, int sourceId, List<CollisionTriangle> triangles)
    {
        var flip = world.GetDeterminant() < 0f;
        var a = Vector3.Transform(new Vector3(-1f, 1f, -1f), world);
        var b = Vector3.Transform(new Vector3(-1f, 1f, 1f), world);
        var c = Vector3.Transform(new Vector3(1f, 1f, 1f), world);
        var d = Vector3.Transform(new Vector3(1f, 1f, -1f), world);

        TryAddTri(a, flip ? c : b, flip ? b : c, sourceId, triangles);
        TryAddTri(a, flip ? d : c, flip ? c : d, sourceId, triangles);
    }

    private static void TryAddTri(Vector3 a, Vector3 b, Vector3 c, int sourceId, List<CollisionTriangle> triangles)
    {
        var cross = Vector3.Cross(b - a, c - a);
        var lenSq = cross.LengthSquared();
        if (!float.IsFinite(lenSq) || lenSq < 1e-6f)
            return;
        var normal = cross / MathF.Sqrt(lenSq);
        if (normal.Y < SpatialCollisionWorld.WalkableNormalMinY)
            return;
        triangles.Add(new CollisionTriangle(a, b, c, normal, 0x7004u, IsWater: false, IsDynamicSgb: false, sourceId));
    }

    private SgbFile? LoadSgbCached(string path, List<string> warnings)
    {
        if (_sgbCache.TryGetValue(path, out var cached))
            return cached;

        SgbFile? loaded = null;
        try
        {
            if (_gameData.FileExists(path))
                loaded = _gameData.GetFile<SgbFile>(path);
        }
        catch (Exception ex)
        {
            warnings.Add($"Failed to load SGB {path}: {ex.Message}");
        }

        _sgbCache[path] = loaded;
        return loaded;
    }

    private byte[]? TryReadBytes(string path)
    {
        try
        {
            if (!_gameData.FileExists(path))
                return null;
            return _gameData.GetFile(path)?.Data;
        }
        catch
        {
            return null;
        }
    }

    private byte[]? TryReadBytesCached(string path)
    {
        if (_rawPcbCache.TryGetValue(path, out var cached))
            return cached;
        var bytes = TryReadBytes(path);
        _rawPcbCache[path] = bytes;
        return bytes;
    }

    private static string StripLastSegment(string path)
    {
        var idx = path.LastIndexOf('/');
        return idx > 0 ? path[..idx] : path;
    }

    private static bool IsDynamicBoxLayerOrName(string layerName, string objName)
    {
        return ContainsAnyToken(layerName, DynamicBoxTokens) || ContainsAnyToken(objName, DynamicBoxTokens);
    }

    private static bool IsDynamicMeshAssetPath(string assetPath)
    {
        var file = Path.GetFileName(assetPath);
        return ContainsAnyToken(file, DynamicMeshAssetTokens);
    }

    // Broad tokens strictly for PushPlayerOut progression/barrier boxes (never mask static walls/rubble meshes).
    private static readonly string[] DynamicBoxTokens =
    [
        "door", "gate", "seal", "barrier", "lift", "elev",
        "lvd_zone", "lvd_remake_zone", "lvd_gimmick", "lvd_route",
        "lvd_b0118", "lvd_b0250", "colwithnavi", "transparent",
        "_gmc", "_sec", "_dor"
    ];

    // Narrow tokens strictly for actual toggleable door/gate/lift collision meshes.
    private static readonly string[] DynamicMeshAssetTokens =
    [
        "door", "gate", "seal", "dr0", "gt0", "lift", "elev",
        "_dor", "_sec"
    ];

    private static bool ContainsAnyToken(string text, string[] tokens)
    {
        if (string.IsNullOrEmpty(text))
            return false;
        for (var i = 0; i < tokens.Length; i++)
        {
            if (text.Contains(tokens[i], StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }
}
