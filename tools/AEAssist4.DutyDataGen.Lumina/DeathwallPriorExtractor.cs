using System.Globalization;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;
using Lumina;
using Lumina.Data.Files;
using Lumina.Data.Parsing.Layer;
using Lumina.Excel.Sheets;

namespace AEAssist4.DutyDataGen.Lumina;

/// <summary>客户端静态资产启发式先验的场地形状。</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
internal enum PriorShapeKind
{
    Unknown = 0,
    Circle = 1,
    Rect = 2,
}

/// <summary>客户端静态资产先验置信度等级（始终属于 Unverified 启发式先验）。</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
internal enum PriorConfidenceLevel
{
    RoughPrior = 0,
    LowPrior = 1,
    MediumPrior = 2,
}

/// <summary>原始 MapRange / EventRange 证据项。</summary>
internal sealed record RawRangeEvidence(
    string SourceLgb,
    string LayerName,
    string RangeKind,
    uint InstanceId,
    string Name,
    string TriggerBoxShape,
    short Priority,
    bool Enabled,
    float CenterX,
    float CenterY,
    float CenterZ,
    float HalfWidthX,
    float HalfLengthZ,
    float RotationYRad);

/// <summary>原始视觉 .mdl 模型证据项（不要求存在物理碰撞）。</summary>
internal sealed record RawVisualModelEvidence(
    string SourceLgb,
    string LayerName,
    string SharedGroupPath,
    string AssetPath,
    string Name,
    uint InstanceId,
    string CollisionType,
    bool IsControllableSharedGroup,
    string MatchedKeyword,
    string KeywordTier,
    float CenterX,
    float CenterY,
    float CenterZ,
    float HalfWidthX,
    float HalfLengthZ,
    float ApproxRadiusYalms,
    float WorldPositionX,
    float WorldPositionZ);

/// <summary>同资产多实例围墙的环形聚类摘要。</summary>
internal sealed record VisualRingClusterDto(
    string AssetPath,
    string SharedGroupPath,
    int InstanceCount,
    float EstimatedRadiusYalms,
    float RadiusStdDevYalms,
    float CenterX,
    float CenterZ,
    string KeywordTier);

/// <summary>融合后的开荒第 0 天候选场地先验。</summary>
internal sealed record DeathwallPriorCandidateDto(
    string Status,
    string SourceKind,
    bool ShouldOverrideWithReplayOrRuntime,
    PriorShapeKind Shape,
    float CenterX,
    float CenterZ,
    float? RadiusYalms,
    float? HalfWidthYalms,
    float? HalfLengthYalms,
    float RotationRad,
    float? MapRangeEnvelopeRadiusYalms,
    PriorConfidenceLevel Confidence,
    string EvidenceSource,
    string Reason,
    string SuggestedPhase1Args);

/// <summary>单个 TerritoryType 的客户端资产即死圈先验报告。</summary>
internal sealed record TerritoryDeathwallPriorDocument(
    int SchemaVersion,
    string Status,
    uint TerritoryId,
    uint? ContentFinderConditionId,
    string? DutyKey,
    string BgPath,
    string LevelDir,
    List<string> LoadedLgbs,
    int ScannedSharedGroupCount,
    int LoadedMdlCount,
    DeathwallPriorCandidateDto RecommendedPrior,
    List<RawRangeEvidence> MapRanges,
    List<RawRangeEvidence> EventRanges,
    List<RawVisualModelEvidence> VisualWallModels,
    List<VisualRingClusterDto> VisualRingClusters,
    List<string> Warnings);

/// <summary>多个 TerritoryType 批量导出先验文档。</summary>
internal sealed record DeathwallPriorBatchDocument(
    int SchemaVersion,
    string Status,
    int TerritoryCount,
    List<TerritoryDeathwallPriorDocument> Territories);

/// <summary>
/// 客户端静态资产（LGB/SGB/视觉 .mdl）场边即死圈启发式先验提取器：
/// 为无实战录像的新高难本提供开荒第 0 天 Unverified 初始候选（中心、形状、外包上界与视觉墙体尺寸）。
/// </summary>
internal static class DeathwallPriorExtractor
{
    private const int DefaultMaxSgbDepth = 4;
    private const float MapRangeEnvelopeInsetYalms = 2.5f;

    private static readonly string[] StrongWallKeywords =
    [
        "wall", "fence", "barrier", "ring", "cir", "circle", "edge", "limit", "frame", "line"
    ];

    private static readonly string[] FloorKeywords =
    [
        "flo", "floor", "arena", "stage", "plat", "field"
    ];

    private static readonly string[] ExcludedSceneryKeywords =
    [
        "sky", "cloud", "distant", "far", "mountain", "star", "tree", "pillar", "column", "gate", "door"
    ];

    private static readonly JsonSerializerOptions WriteJsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() }
    };

    /// <summary>执行 <c>extract-deathwall-prior</c> CLI 子命令。</summary>
    public static int Run(Dictionary<string, string> opts)
    {
        var gameDir = Program.RequireOption(opts, "game");
        var territoryRaw = Program.RequireOption(opts, "territory");
        var territoryIds = ParseTerritoryIds(territoryRaw);

        opts.TryGetValue("data", out var dataDir);
        opts.TryGetValue("out", out var outPath);
        var maxSgbDepth = DefaultMaxSgbDepth;
        if (opts.TryGetValue("max-sgb-depth", out var depthRaw))
        {
            if (!int.TryParse(depthRaw, NumberStyles.Integer, CultureInfo.InvariantCulture, out maxSgbDepth) || maxSgbDepth is < 0 or > 8)
                throw new ArgumentException($"Expected integer in 0..8 for --max-sgb-depth, got '{depthRaw}'.");
        }

        Dictionary<uint, Program.DutyMetaRich>? metaMap = null;
        if (!string.IsNullOrWhiteSpace(dataDir))
            metaMap = Program.LoadDutyMetadata(dataDir);

        var docs = new List<TerritoryDeathwallPriorDocument>(territoryIds.Count);
        using (var gameData = Program.OpenGameData(gameDir))
        {
            var sgbCache = new Dictionary<string, SgbFile?>(StringComparer.OrdinalIgnoreCase);
            var mdlBoundsCache = new Dictionary<string, (Vector3 Min, Vector3 Max)?>(StringComparer.OrdinalIgnoreCase);

            foreach (var tid in territoryIds)
            {
                Program.DutyMetaRich? meta = null;
                metaMap?.TryGetValue(tid, out meta);
                var doc = ExtractTerritoryPrior(gameData, tid, meta, maxSgbDepth, sgbCache, mdlBoundsCache);
                docs.Add(doc);
                PrintSummary(doc);
            }
        }

        var json = docs.Count == 1
            ? JsonSerializer.Serialize(docs[0], WriteJsonOptions)
            : JsonSerializer.Serialize(new DeathwallPriorBatchDocument(1, "Unverified", docs.Count, docs), WriteJsonOptions);

        if (!string.IsNullOrWhiteSpace(outPath))
        {
            FlowJsonOptions.WriteTextAtomic(outPath, json);
            Console.WriteLine($"[extract-deathwall-prior] Wrote {docs.Count} territory prior(s) -> {Path.GetFullPath(outPath)}");
        }
        else
        {
            Console.Out.WriteLine(json);
        }

        return 0;
    }

    /// <summary>从已打开的 Lumina <see cref="GameData"/> 中提取单个副本的启发式先验。</summary>
    internal static TerritoryDeathwallPriorDocument ExtractTerritoryPrior(
        GameData gameData,
        uint territoryId,
        Program.DutyMetaRich? meta,
        int maxSgbDepth,
        Dictionary<string, SgbFile?> sgbCache,
        Dictionary<string, (Vector3 Min, Vector3 Max)?> mdlBoundsCache)
    {
        var terrSheet = gameData.GetExcelSheet<TerritoryType>()
            ?? throw new InvalidOperationException("Failed to load TerritoryType sheet.");
        if (!terrSheet.TryGetRow(territoryId, out var terr))
            throw new ArgumentException($"TerritoryType row {territoryId} not found.");

        var bgPath = terr.Bg.ToString();
        if (string.IsNullOrWhiteSpace(bgPath))
            throw new InvalidOperationException($"TerritoryType {territoryId} has empty Bg path.");

        var levelDir = bgPath.Contains('/') ? bgPath[..bgPath.LastIndexOf('/')] : bgPath;
        var loadedLgbs = new List<string>();
        var mapRanges = new List<RawRangeEvidence>();
        var eventRanges = new List<RawRangeEvidence>();
        var visualModels = new List<RawVisualModelEvidence>();
        var warnings = new List<string>();
        var scannedSgbs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var loadedMdls = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var activeSgbStack = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        string[] lgbNames = ["planmap.lgb", "planevent.lgb", "bg.lgb", "vfx.lgb"];
        foreach (var lgbName in lgbNames)
        {
            var relPath = $"bg/{levelDir}/{lgbName}";
            if (!gameData.FileExists(relPath))
                continue;

            LgbFile? lgb;
            try
            {
                lgb = gameData.GetFile<LgbFile>(relPath);
            }
            catch (Exception ex)
            {
                warnings.Add($"Failed to load {relPath}: {ex.Message}");
                continue;
            }
            if (lgb is null)
                continue;

            loadedLgbs.Add(relPath);
            foreach (var layer in lgb.Layers)
            {
                var layerName = layer.Name ?? string.Empty;
                foreach (var obj in layer.InstanceObjects)
                {
                    WalkInstanceObject(
                        gameData,
                        lgbName,
                        layerName,
                        obj,
                        Matrix4x4.Identity,
                        sharedGroupPath: string.Empty,
                        isControllableSgb: false,
                        depth: 0,
                        maxSgbDepth,
                        sgbCache,
                        mdlBoundsCache,
                        scannedSgbs,
                        loadedMdls,
                        activeSgbStack,
                        mapRanges,
                        eventRanges,
                        visualModels,
                        warnings);
                }
            }
        }

        var centerForCluster = EstimateCenter(mapRanges, eventRanges, visualModels, warnings);
        var ringClusters = BuildVisualRingClusters(visualModels, centerForCluster);
        var recommended = SynthesizePrior(mapRanges, eventRanges, visualModels, ringClusters, warnings);

        return new TerritoryDeathwallPriorDocument(
            SchemaVersion: 1,
            Status: "Unverified",
            TerritoryId: territoryId,
            ContentFinderConditionId: meta?.ContentFinderConditionId,
            DutyKey: meta?.DutyKey,
            BgPath: bgPath,
            LevelDir: levelDir,
            LoadedLgbs: loadedLgbs,
            ScannedSharedGroupCount: scannedSgbs.Count,
            LoadedMdlCount: loadedMdls.Count,
            RecommendedPrior: recommended,
            MapRanges: mapRanges,
            EventRanges: eventRanges,
            VisualWallModels: visualModels,
            VisualRingClusters: ringClusters,
            Warnings: warnings.Distinct(StringComparer.Ordinal).ToList());
    }

    private static void WalkInstanceObject(
        GameData gameData,
        string sourceLgb,
        string layerName,
        LayerCommon.InstanceObject obj,
        Matrix4x4 parentWorld,
        string sharedGroupPath,
        bool isControllableSgb,
        int depth,
        int maxSgbDepth,
        Dictionary<string, SgbFile?> sgbCache,
        Dictionary<string, (Vector3 Min, Vector3 Max)?> mdlBoundsCache,
        HashSet<string> scannedSgbs,
        HashSet<string> loadedMdls,
        HashSet<string> activeSgbStack,
        List<RawRangeEvidence> mapRanges,
        List<RawRangeEvidence> eventRanges,
        List<RawVisualModelEvidence> visualModels,
        List<string> warnings)
    {
        var world = TransformMatrix(obj.Transform) * parentWorld;
        var worldPos = new Vector3(world.M41, world.M42, world.M43);
        if (!Program.IsFinite(worldPos))
            return;

        switch (obj.Object)
        {
            case LayerCommon.MapRangeInstanceObject mr:
            {
                var scale = ExtractWorldScale(world);
                mapRanges.Add(new RawRangeEvidence(
                    SourceLgb: sourceLgb,
                    LayerName: layerName,
                    RangeKind: "MapRange",
                    InstanceId: obj.InstanceId,
                    Name: obj.Name ?? string.Empty,
                    TriggerBoxShape: mr.ParentData.TriggerBoxShape.ToString(),
                    Priority: mr.ParentData.Priority,
                    Enabled: mr.ParentData.Enabled != 0,
                    CenterX: RoundCoord(worldPos.X),
                    CenterY: RoundCoord(worldPos.Y),
                    CenterZ: RoundCoord(worldPos.Z),
                    HalfWidthX: RoundSize(scale.X),
                    HalfLengthZ: RoundSize(scale.Z),
                    RotationYRad: RoundCoord(obj.Transform.Rotation.Y)));
                break;
            }

            case LayerCommon.EventRangeInstanceObject er:
            {
                var scale = ExtractWorldScale(world);
                eventRanges.Add(new RawRangeEvidence(
                    SourceLgb: sourceLgb,
                    LayerName: layerName,
                    RangeKind: "EventRange",
                    InstanceId: obj.InstanceId,
                    Name: obj.Name ?? string.Empty,
                    TriggerBoxShape: er.ParentData.TriggerBoxShape.ToString(),
                    Priority: er.ParentData.Priority,
                    Enabled: er.ParentData.Enabled != 0,
                    CenterX: RoundCoord(worldPos.X),
                    CenterY: RoundCoord(worldPos.Y),
                    CenterZ: RoundCoord(worldPos.Z),
                    HalfWidthX: RoundSize(scale.X),
                    HalfLengthZ: RoundSize(scale.Z),
                    RotationYRad: RoundCoord(obj.Transform.Rotation.Y)));
                break;
            }

            case LayerCommon.SharedGroupInstanceObject sg:
            {
                var sgPath = sg.AssetPath ?? string.Empty;
                if (string.IsNullOrWhiteSpace(sgPath) || depth >= maxSgbDepth)
                    break;
                if (!activeSgbStack.Add(sgPath))
                    break;

                try
                {
                    scannedSgbs.Add(sgPath);
                    var sgb = LoadSgbCached(gameData, sgPath, sgbCache, warnings);
                    if (sgb is null)
                        break;

                    var controllable = isControllableSgb || sg.IsCollisionControllableWithoutEObj != 0;
                    var hasChildMdl = false;
                    foreach (var group in sgb.LayerGroups)
                    {
                        foreach (var subLayer in group.Layers)
                        {
                            var subLayerName = string.IsNullOrEmpty(subLayer.Name) ? layerName : subLayer.Name;
                            foreach (var subObj in subLayer.InstanceObjects)
                            {
                                if (subObj.Object is LayerCommon.BGInstanceObject or LayerCommon.SharedGroupInstanceObject)
                                    hasChildMdl = true;
                                WalkInstanceObject(
                                    gameData,
                                    sourceLgb,
                                    subLayerName,
                                    subObj,
                                    world,
                                    sgPath,
                                    controllable,
                                    depth + 1,
                                    maxSgbDepth,
                                    sgbCache,
                                    mdlBoundsCache,
                                    scannedSgbs,
                                    loadedMdls,
                                    activeSgbStack,
                                    mapRanges,
                                    eventRanges,
                                    visualModels,
                                    warnings);
                            }
                        }
                    }

                    if (!hasChildMdl && sgPath.Contains("sgvf_", StringComparison.OrdinalIgnoreCase))
                    {
                        var (kw, tier) = ClassifyVisualAssetKeyword(sgPath, string.Empty, obj.Name ?? string.Empty);
                        if (kw is not null)
                            warnings.Add($"VFX-only SharedGroup matched '{kw}' ({tier}) without .mdl: {sgPath}");
                    }
                }
                finally
                {
                    activeSgbStack.Remove(sgPath);
                }
                break;
            }

            case LayerCommon.BGInstanceObject bg:
            {
                var assetPath = bg.AssetPath ?? string.Empty;
                if (string.IsNullOrWhiteSpace(assetPath))
                    break;

                var (matchedKeyword, tier) = ClassifyVisualAssetKeyword(assetPath, sharedGroupPath, obj.Name ?? string.Empty);
                if (matchedKeyword is null || tier is null)
                    break;

                var bounds = LoadModelBoundsCached(gameData, assetPath, mdlBoundsCache, warnings);
                if (bounds is not var (bMin, bMax))
                    break;

                loadedMdls.Add(assetPath);
                var (wMin, wMax) = TransformAabb(bMin, bMax, world);
                var wCenter = (wMin + wMax) * 0.5f;
                var hw = MathF.Max(0f, (wMax.X - wMin.X) * 0.5f);
                var hl = MathF.Max(0f, (wMax.Z - wMin.Z) * 0.5f);
                var approxR = (hw + hl) * 0.5f;

                visualModels.Add(new RawVisualModelEvidence(
                    SourceLgb: sourceLgb,
                    LayerName: layerName,
                    SharedGroupPath: sharedGroupPath,
                    AssetPath: assetPath,
                    Name: obj.Name ?? string.Empty,
                    InstanceId: obj.InstanceId,
                    CollisionType: bg.CollisionType.ToString(),
                    IsControllableSharedGroup: isControllableSgb,
                    MatchedKeyword: matchedKeyword,
                    KeywordTier: tier,
                    CenterX: RoundCoord(wCenter.X),
                    CenterY: RoundCoord(wCenter.Y),
                    CenterZ: RoundCoord(wCenter.Z),
                    HalfWidthX: RoundSize(hw),
                    HalfLengthZ: RoundSize(hl),
                    ApproxRadiusYalms: RoundSize(approxR),
                    WorldPositionX: RoundCoord(worldPos.X),
                    WorldPositionZ: RoundCoord(worldPos.Z)));
                break;
            }
        }
    }

    /// <summary>识别视觉资产路径与名称是否命中场边墙体或地面先验关键词，并排除远景装饰物。</summary>
    internal static (string? Keyword, string? Tier) ClassifyVisualAssetKeyword(string assetPath, string sharedGroupPath, string instanceName)
    {
        var fileName = Path.GetFileNameWithoutExtension(assetPath) ?? string.Empty;
        var sgbFileName = string.IsNullOrWhiteSpace(sharedGroupPath) ? string.Empty : (Path.GetFileNameWithoutExtension(sharedGroupPath) ?? string.Empty);
        var combined = $"{fileName} {sgbFileName} {instanceName}";

        if (ContainsAnyToken(fileName, ExcludedSceneryKeywords))
            return (null, null);

        foreach (var kw in StrongWallKeywords)
        {
            if (ContainsWordOrSubtoken(fileName, kw) || ContainsWordOrSubtoken(combined, kw))
                return (kw, "Wall");
        }

        foreach (var kw in FloorKeywords)
        {
            if (ContainsWordOrSubtoken(fileName, kw))
                return (kw, "Floor");
        }

        return (null, null);
    }

    /// <summary>对同资产多实例的小件围墙做环形聚类以估算外墙半径。</summary>
    internal static List<VisualRingClusterDto> BuildVisualRingClusters(
        IReadOnlyList<RawVisualModelEvidence> visualModels,
        Vector2 arenaCenter)
    {
        var clusters = new List<VisualRingClusterDto>();
        var groups = visualModels
            .Where(static m => string.Equals(m.KeywordTier, "Wall", StringComparison.OrdinalIgnoreCase) && m.ApproxRadiusYalms < 22f)
            .GroupBy(static m => m.AssetPath, StringComparer.OrdinalIgnoreCase);

        foreach (var g in groups.OrderBy(static grp => grp.Key, StringComparer.OrdinalIgnoreCase))
        {
            var items = g.ToList();
            if (items.Count < 4)
                continue;

            var radii = new float[items.Count];
            var sumR = 0f;
            for (var i = 0; i < items.Count; i++)
            {
                var r = Vector2.Distance(new Vector2(items[i].WorldPositionX, items[i].WorldPositionZ), arenaCenter);
                radii[i] = r;
                sumR += r;
            }
            var meanR = sumR / items.Count;
            if (meanR is < 8f or > 38f)
                continue;

            var sumSq = 0f;
            for (var i = 0; i < radii.Length; i++)
            {
                var d = radii[i] - meanR;
                sumSq += d * d;
            }
            var stdR = MathF.Sqrt(sumSq / radii.Length);
            if (stdR > 1.25f)
                continue;

            clusters.Add(new VisualRingClusterDto(
                AssetPath: items[0].AssetPath,
                SharedGroupPath: items[0].SharedGroupPath,
                InstanceCount: items.Count,
                EstimatedRadiusYalms: RoundSize(meanR),
                RadiusStdDevYalms: RoundCoord(stdR),
                CenterX: RoundCoord(arenaCenter.X),
                CenterZ: RoundCoord(arenaCenter.Y),
                KeywordTier: "Wall"));
        }

        return clusters;
    }

    /// <summary>纯内存多源先验融合（零 Lumina 依赖，供单测直接调用）。</summary>
    internal static DeathwallPriorCandidateDto SynthesizePrior(
        IReadOnlyList<RawRangeEvidence> mapRanges,
        IReadOnlyList<RawRangeEvidence> eventRanges,
        IReadOnlyList<RawVisualModelEvidence> visualModels,
        IReadOnlyList<VisualRingClusterDto> ringClusters,
        List<string> warnings)
    {
        var center = EstimateCenter(mapRanges, eventRanges, visualModels, warnings);
        var bestMapRange = SelectPrimaryMapRange(mapRanges);

        float? envelopeRadius = null;
        var mapRangeShape = PriorShapeKind.Unknown;
        var mapRangeRot = 0f;
        if (bestMapRange is not null)
        {
            envelopeRadius = MathF.Max(bestMapRange.HalfWidthX, bestMapRange.HalfLengthZ);
            mapRangeShape = ParseRangeShape(bestMapRange.TriggerBoxShape);
            mapRangeRot = bestMapRange.RotationYRad;
        }

        // 1. 筛选与主中心对齐且尺寸合理的 EventRange（过滤 M8S 式传送门/石柱/全场触发器）。
        var centeredEventRanges = eventRanges
            .Where(er =>
            {
                var size = MathF.Max(er.HalfWidthX, er.HalfLengthZ);
                if (size is < 10f or > 35f)
                    return false;
                if (Vector2.Distance(new Vector2(er.CenterX, er.CenterZ), center) > 4.0f)
                    return false;
                if (envelopeRadius.HasValue && size > envelopeRadius.Value + 1.0f)
                    return false;
                return true;
            })
            .OrderBy(er => MathF.Abs(Vector2.Distance(new Vector2(er.CenterX, er.CenterZ), center)))
            .ThenBy(er => MathF.Max(er.HalfWidthX, er.HalfLengthZ))
            .ToList();

        var bestEventRange = centeredEventRanges.FirstOrDefault();

        // 2. 筛选居中强视觉墙体大件模型（尺寸 8..38y，偏心 <= 2.5y）。
        var centeredWallModels = visualModels
            .Where(m =>
            {
                if (!string.Equals(m.KeywordTier, "Wall", StringComparison.OrdinalIgnoreCase))
                    return false;
                if (m.ApproxRadiusYalms is < 8f or > 38f)
                    return false;
                if (Vector2.Distance(new Vector2(m.CenterX, m.CenterZ), center) > 2.5f)
                    return false;
                if (envelopeRadius.HasValue && m.ApproxRadiusYalms > envelopeRadius.Value + 1.0f)
                    return false;
                return true;
            })
            .OrderBy(m => m.IsControllableSharedGroup ? 0 : 1)
            .ThenBy(m => MathF.Abs(Vector2.Distance(new Vector2(m.CenterX, m.CenterZ), center)))
            .ThenByDescending(m => m.ApproxRadiusYalms)
            .ToList();

        var bestWallModel = centeredWallModels.FirstOrDefault();
        var bestRingCluster = ringClusters
            .Where(rc => !envelopeRadius.HasValue || rc.EstimatedRadiusYalms <= envelopeRadius.Value + 1.0f)
            .OrderBy(rc => rc.RadiusStdDevYalms)
            .ThenByDescending(rc => rc.InstanceCount)
            .FirstOrDefault();

        // 3. 判别最终形状。
        var shape = bestEventRange is not null
            ? ParseRangeShape(bestEventRange.TriggerBoxShape)
            : mapRangeShape;
        var shapeNote = string.Empty;
        if (bestRingCluster is not null && bestRingCluster.InstanceCount >= 6 && bestRingCluster.RadiusStdDevYalms <= 0.5f && shape == PriorShapeKind.Rect)
        {
            shapeNote = " (Note: MapRange is Box, but instanced wall ring is tightly circular; verify shape.)";
        }
        if (shape == PriorShapeKind.Unknown)
        {
            if (bestRingCluster is not null)
                shape = PriorShapeKind.Circle;
            else if (bestWallModel is not null)
                shape = MathF.Abs(bestWallModel.HalfWidthX - bestWallModel.HalfLengthZ) <= 1.0f ? PriorShapeKind.Circle : PriorShapeKind.Rect;
        }

        // 4. 按证据优先级合成候选先验。
        var hasMatchingEventRange = false;
        if (bestWallModel is not null)
        {
            var wallR = bestWallModel.ApproxRadiusYalms;
            if (bestEventRange is not null)
            {
                var erR = MathF.Max(bestEventRange.HalfWidthX, bestEventRange.HalfLengthZ);
                hasMatchingEventRange = MathF.Abs(erR - wallR) <= 1.5f;
            }
            var conf = hasMatchingEventRange ? PriorConfidenceLevel.MediumPrior : PriorConfidenceLevel.LowPrior;
            var reason = hasMatchingEventRange
                ? $"Centered visual wall model '{Path.GetFileName(bestWallModel.AssetPath)}' (r~{wallR:F2}y) corroborated by centered EventRange.{shapeNote}"
                : $"Centered visual wall model '{Path.GetFileName(bestWallModel.AssetPath)}' (r~{wallR:F2}y).{shapeNote}";
            return BuildCandidate(
                shape,
                center,
                shape == PriorShapeKind.Rect ? bestWallModel.HalfWidthX : wallR,
                shape == PriorShapeKind.Rect ? bestWallModel.HalfLengthZ : wallR,
                mapRangeRot,
                envelopeRadius,
                conf,
                "visual_wall_model",
                reason);
        }

        if (bestRingCluster is not null)
        {
            var ringR = bestRingCluster.EstimatedRadiusYalms;
            if (bestEventRange is not null)
            {
                var erR = MathF.Max(bestEventRange.HalfWidthX, bestEventRange.HalfLengthZ);
                hasMatchingEventRange = MathF.Abs(erR - ringR) <= 1.5f;
            }
            var conf = hasMatchingEventRange ? PriorConfidenceLevel.MediumPrior : PriorConfidenceLevel.LowPrior;
            var reason = $"Instanced wall ring cluster '{Path.GetFileName(bestRingCluster.AssetPath)}' (n={bestRingCluster.InstanceCount}, r={ringR:F2}y, std={bestRingCluster.RadiusStdDevYalms:F2}y).{shapeNote}";
            return BuildCandidate(
                shape == PriorShapeKind.Unknown ? PriorShapeKind.Circle : shape,
                center,
                ringR,
                ringR,
                mapRangeRot,
                envelopeRadius,
                conf,
                "visual_wall_ring_cluster",
                reason);
        }

        if (bestEventRange is not null)
        {
            var erW = bestEventRange.HalfWidthX;
            var erL = bestEventRange.HalfLengthZ;
            var erSize = MathF.Max(erW, erL);
            var isTighterThanMap = !envelopeRadius.HasValue || erSize < envelopeRadius.Value - 0.5f;
            if (isTighterThanMap)
            {
                return BuildCandidate(
                    shape == PriorShapeKind.Unknown ? PriorShapeKind.Circle : shape,
                    center,
                    erW,
                    erL,
                    bestEventRange.RotationYRad,
                    envelopeRadius,
                    PriorConfidenceLevel.LowPrior,
                    "centered_event_range",
                    $"Centered EventRange '{bestEventRange.Name}' (shape={bestEventRange.TriggerBoxShape}, enabled={bestEventRange.Enabled}, size={erSize:F2}y). Verify with replay logs or runtime learner.");
            }
        }

        if (bestMapRange is not null)
        {
            var estW = MathF.Max(8f, bestMapRange.HalfWidthX - MapRangeEnvelopeInsetYalms);
            var estL = MathF.Max(8f, bestMapRange.HalfLengthZ - MapRangeEnvelopeInsetYalms);
            warnings.Add("No centered EventRange or visual wall model matched; fell back to inset MapRange envelope. Calibrate with Phase 1 mine-deathwall or Phase 3 RuntimeDeathwallLearner.");
            return BuildCandidate(
                mapRangeShape == PriorShapeKind.Unknown ? PriorShapeKind.Circle : mapRangeShape,
                center,
                estW,
                estL,
                mapRangeRot,
                envelopeRadius,
                PriorConfidenceLevel.RoughPrior,
                "map_range_envelope_fallback",
                $"Fallback from MapRange '{bestMapRange.Name}' envelope ({envelopeRadius:F2}y) inset by {MapRangeEnvelopeInsetYalms:F1}y; shape prior={mapRangeShape}.");
        }

        warnings.Add("No usable MapRange, EventRange, or visual wall evidence found for this territory.");
        return new DeathwallPriorCandidateDto(
            Status: "Unverified",
            SourceKind: "ClientAssetHeuristicPrior",
            ShouldOverrideWithReplayOrRuntime: true,
            Shape: PriorShapeKind.Unknown,
            CenterX: RoundCoord(center.X),
            CenterZ: RoundCoord(center.Y),
            RadiusYalms: null,
            HalfWidthYalms: null,
            HalfLengthYalms: null,
            RotationRad: 0f,
            MapRangeEnvelopeRadiusYalms: null,
            Confidence: PriorConfidenceLevel.RoughPrior,
            EvidenceSource: "none",
            Reason: "No usable client asset boundary evidence found.",
            SuggestedPhase1Args: BuildSuggestedPhase1Args(center, PriorShapeKind.Unknown));
    }

    private static DeathwallPriorCandidateDto BuildCandidate(
        PriorShapeKind shape,
        Vector2 center,
        float halfW,
        float halfL,
        float rotRad,
        float? envelopeRadius,
        PriorConfidenceLevel confidence,
        string evidenceSource,
        string reason)
    {
        var effShape = shape == PriorShapeKind.Unknown ? PriorShapeKind.Circle : shape;
        var r = RoundSize(MathF.Max(halfW, halfL));
        return new DeathwallPriorCandidateDto(
            Status: "Unverified",
            SourceKind: "ClientAssetHeuristicPrior",
            ShouldOverrideWithReplayOrRuntime: true,
            Shape: effShape,
            CenterX: RoundCoord(center.X),
            CenterZ: RoundCoord(center.Y),
            RadiusYalms: effShape == PriorShapeKind.Circle ? r : null,
            HalfWidthYalms: effShape == PriorShapeKind.Rect ? RoundSize(halfW) : null,
            HalfLengthYalms: effShape == PriorShapeKind.Rect ? RoundSize(halfL) : null,
            RotationRad: effShape == PriorShapeKind.Rect ? RoundCoord(rotRad) : 0f,
            MapRangeEnvelopeRadiusYalms: envelopeRadius.HasValue ? RoundSize(envelopeRadius.Value) : null,
            Confidence: confidence,
            EvidenceSource: evidenceSource,
            Reason: reason,
            SuggestedPhase1Args: BuildSuggestedPhase1Args(center, effShape));
    }

    private static string BuildSuggestedPhase1Args(Vector2 center, PriorShapeKind shape)
    {
        var shapeArg = shape switch
        {
            PriorShapeKind.Circle => "circle",
            PriorShapeKind.Rect => "rect",
            _ => "auto"
        };
        return FormattableString.Invariant($"--center {RoundCoord(center.X)},{RoundCoord(center.Y)} --shape {shapeArg}");
    }

    private static Vector2 EstimateCenter(
        IReadOnlyList<RawRangeEvidence> mapRanges,
        IReadOnlyList<RawRangeEvidence> eventRanges,
        IReadOnlyList<RawVisualModelEvidence> visualModels,
        List<string> warnings)
    {
        var bestMap = SelectPrimaryMapRange(mapRanges);
        if (bestMap is not null)
            return new Vector2(bestMap.CenterX, bestMap.CenterZ);

        var reasonableEr = eventRanges
            .Where(static er => MathF.Max(er.HalfWidthX, er.HalfLengthZ) is >= 10f and <= 35f)
            .OrderBy(static er => Vector2.Distance(new Vector2(er.CenterX, er.CenterZ), new Vector2(100f, 100f)))
            .FirstOrDefault();
        if (reasonableEr is not null)
            return new Vector2(reasonableEr.CenterX, reasonableEr.CenterZ);

        var reasonableModel = visualModels
            .Where(static m => m.ApproxRadiusYalms is >= 10f and <= 38f)
            .OrderBy(static m => string.Equals(m.KeywordTier, "Wall", StringComparison.OrdinalIgnoreCase) ? 0 : 1)
            .ThenBy(static m => Vector2.Distance(new Vector2(m.CenterX, m.CenterZ), new Vector2(100f, 100f)))
            .FirstOrDefault();
        if (reasonableModel is not null)
            return new Vector2(reasonableModel.CenterX, reasonableModel.CenterZ);

        warnings.Add("Could not infer arena center from MapRange/EventRange/models; defaulted to (100, 100).");
        return new Vector2(100f, 100f);
    }

    private static RawRangeEvidence? SelectPrimaryMapRange(IReadOnlyList<RawRangeEvidence> mapRanges)
    {
        var canonical = new Vector2(100f, 100f);
        var candidates = mapRanges
            .Where(static mr => MathF.Max(mr.HalfWidthX, mr.HalfLengthZ) is >= 8f and <= 60f)
            .ToList();
        if (candidates.Count == 0)
            return null;

        var nearCanonical = candidates
            .Where(mr => Vector2.Distance(new Vector2(mr.CenterX, mr.CenterZ), canonical) <= 5.0f)
            .OrderByDescending(static mr => mr.Priority)
            .ThenBy(static mr => MathF.Abs(MathF.Max(mr.HalfWidthX, mr.HalfLengthZ) - 22f))
            .FirstOrDefault();
        if (nearCanonical is not null)
            return nearCanonical;

        return candidates
            .OrderByDescending(static mr => mr.Priority)
            .ThenBy(static mr => MathF.Abs(MathF.Max(mr.HalfWidthX, mr.HalfLengthZ) - 22f))
            .First();
    }

    private static PriorShapeKind ParseRangeShape(string triggerBoxShape)
    {
        if (triggerBoxShape.Contains("Cylinder", StringComparison.OrdinalIgnoreCase)
            || triggerBoxShape.Contains("Sphere", StringComparison.OrdinalIgnoreCase))
            return PriorShapeKind.Circle;
        if (triggerBoxShape.Contains("Box", StringComparison.OrdinalIgnoreCase))
            return PriorShapeKind.Rect;
        return PriorShapeKind.Unknown;
    }

    private static bool ContainsAnyToken(string text, string[] tokens)
    {
        for (var i = 0; i < tokens.Length; i++)
        {
            if (text.Contains(tokens[i], StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    private static bool ContainsWordOrSubtoken(string text, string keyword)
    {
        if (string.IsNullOrEmpty(text))
            return false;

        // 对短词（如 cir / flo / line）要求作为下划线/非字母边界子词出现，避免误匹配其他英文单词。
        if (keyword.Length <= 3)
        {
            var idx = 0;
            while ((idx = text.IndexOf(keyword, idx, StringComparison.OrdinalIgnoreCase)) >= 0)
            {
                var leftOk = idx == 0 || !char.IsLetter(text[idx - 1]);
                var rightPos = idx + keyword.Length;
                var rightOk = rightPos >= text.Length || !char.IsLetter(text[rightPos]);
                if (leftOk || rightOk)
                    return true;
                idx += keyword.Length;
            }
            return false;
        }

        return text.Contains(keyword, StringComparison.OrdinalIgnoreCase);
    }

    private static SgbFile? LoadSgbCached(
        GameData gameData,
        string path,
        Dictionary<string, SgbFile?> cache,
        List<string> warnings)
    {
        if (cache.TryGetValue(path, out var existing))
            return existing;

        SgbFile? loaded = null;
        try
        {
            if (gameData.FileExists(path))
                loaded = gameData.GetFile<SgbFile>(path);
        }
        catch (Exception ex)
        {
            warnings.Add($"Failed to load SGB '{path}': {ex.Message}");
        }
        cache[path] = loaded;
        return loaded;
    }

    private static (Vector3 Min, Vector3 Max)? LoadModelBoundsCached(
        GameData gameData,
        string path,
        Dictionary<string, (Vector3 Min, Vector3 Max)?> cache,
        List<string> warnings)
    {
        if (cache.TryGetValue(path, out var existing))
            return existing;

        (Vector3 Min, Vector3 Max)? loaded = null;
        try
        {
            if (gameData.FileExists(path) && gameData.GetFile<MdlFile>(path) is { } mdl)
            {
                var bb = mdl.ModelBoundingBoxes;
                var min = new Vector3(bb.Min[0], bb.Min[1], bb.Min[2]);
                var max = new Vector3(bb.Max[0], bb.Max[1], bb.Max[2]);
                if (Program.IsFinite(min) && Program.IsFinite(max) && min.X <= max.X && min.Y <= max.Y && min.Z <= max.Z)
                    loaded = (min, max);
            }
        }
        catch (Exception ex)
        {
            warnings.Add($"Failed to load MDL bounds '{path}': {ex.Message}");
        }
        cache[path] = loaded;
        return loaded;
    }

    private static (Vector3 Min, Vector3 Max) TransformAabb(Vector3 min, Vector3 max, Matrix4x4 world)
    {
        var wmin = new Vector3(float.MaxValue);
        var wmax = new Vector3(float.MinValue);
        for (var i = 0; i < 8; i++)
        {
            var corner = new Vector3(
                (i & 1) != 0 ? max.X : min.X,
                (i & 2) != 0 ? max.Y : min.Y,
                (i & 4) != 0 ? max.Z : min.Z);
            var tp = Vector3.Transform(corner, world);
            wmin = Vector3.Min(wmin, tp);
            wmax = Vector3.Max(wmax, tp);
        }
        return (wmin, wmax);
    }

    private static Vector3 ExtractWorldScale(Matrix4x4 m) => new(
        new Vector3(m.M11, m.M12, m.M13).Length(),
        new Vector3(m.M21, m.M22, m.M23).Length(),
        new Vector3(m.M31, m.M32, m.M33).Length());

    private static Matrix4x4 TransformMatrix(global::Lumina.Data.Parsing.Common.Transformation t) =>
        Matrix4x4.CreateScale(t.Scale.X, t.Scale.Y, t.Scale.Z)
        * Matrix4x4.CreateRotationX(t.Rotation.X)
        * Matrix4x4.CreateRotationY(t.Rotation.Y)
        * Matrix4x4.CreateRotationZ(t.Rotation.Z)
        * Matrix4x4.CreateTranslation(t.Translation.X, t.Translation.Y, t.Translation.Z);

    private static List<uint> ParseTerritoryIds(string raw)
    {
        var result = new List<uint>();
        var parts = raw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (var p in parts)
        {
            if (!uint.TryParse(p, NumberStyles.Integer, CultureInfo.InvariantCulture, out var id) || id == 0u)
                throw new ArgumentException($"Invalid --territory ID: '{p}'.");
            if (!result.Contains(id))
                result.Add(id);
        }
        if (result.Count == 0)
            throw new ArgumentException("At least one valid --territory ID is required.");
        return result;
    }

    private static void PrintSummary(TerritoryDeathwallPriorDocument doc)
    {
        var p = doc.RecommendedPrior;
        var sizeText = p.Shape == PriorShapeKind.Rect
            ? $"hw={p.HalfWidthYalms:F2} hl={p.HalfLengthYalms:F2}"
            : $"r={p.RadiusYalms?.ToString("F2", CultureInfo.InvariantCulture) ?? "none"}";
        Console.WriteLine($"[extract-deathwall-prior] T={doc.TerritoryId} ({doc.DutyKey ?? doc.LevelDir}) shape={p.Shape} center=({p.CenterX:F2},{p.CenterZ:F2}) {sizeText} env={p.MapRangeEnvelopeRadiusYalms?.ToString("F2", CultureInfo.InvariantCulture) ?? "none"} conf={p.Confidence} src={p.EvidenceSource} | map={doc.MapRanges.Count} er={doc.EventRanges.Count} mdl={doc.VisualWallModels.Count} rings={doc.VisualRingClusters.Count} sgb={doc.ScannedSharedGroupCount}");
    }

    private static float RoundCoord(float v) => MathF.Round(v, 2);
    private static float RoundSize(float v) => MathF.Round(v * 20f) * 0.05f;
}
