using System.Numerics;
using System.Text.Json;
using Lumina;
using Lumina.Data.Parsing.Layer;
using Lumina.Excel.Sheets;

namespace AEAssist4.DutyDataGen.Lumina;

/// <summary>
/// Lumina LGB 动态地形与碰撞体提取器：
/// 读取目标 TerritoryType 的 bg.lgb / planmap.lgb / planevent.lgb，提取含碰撞 BG 对象、
/// CollisionBox、EnvLocation 与 EventRange，并对疑似可破坏瓦片网格做聚类输出 JSON。
/// </summary>
internal static class TerrainExtractor
{
    private const float SameElevationDeltaY = 1.0f;
    private const float ScaleMatchTolerance = 0.05f;
    private const float PitchDedupeTolerance = 0.25f;
    private const int MinCandidateTileGroupSize = 4;

    private static readonly JsonSerializerOptions WriteJsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    /// <summary>执行 <c>extract-terrain</c> 子命令。</summary>
    public static int Run(Dictionary<string, string> opts)
    {
        var gameDir = Program.RequireOption(opts, "game");
        var territoryRaw = Program.RequireOption(opts, "territory");
        if (!uint.TryParse(territoryRaw, out var territoryId) || territoryId == 0u)
            throw new ArgumentException($"Invalid --territory value: '{territoryRaw}'.");

        opts.TryGetValue("data", out var dataDir);
        opts.TryGetValue("out", out var outPath);

        string bgPath;
        string levelDir;
        var bgObjects = new List<TerrainBgObjectDto>();
        var collisionBoxes = new List<TerrainCollisionBoxDto>();
        var envLocations = new List<TerrainEnvLocationDto>();
        var eventRanges = new List<TerrainEventRangeDto>();
        var loadedLgbs = new List<string>();

        using (var gameData = Program.OpenGameData(gameDir))
        {
            var terrSheet = gameData.GetExcelSheet<TerritoryType>()
                ?? throw new InvalidOperationException("Failed to load TerritoryType sheet.");
            if (!terrSheet.TryGetRow(territoryId, out var terr))
                throw new ArgumentException($"TerritoryType row {territoryId} not found.");

            bgPath = terr.Bg.ToString();
            if (string.IsNullOrWhiteSpace(bgPath))
                throw new InvalidOperationException($"TerritoryType {territoryId} has empty Bg path.");

            levelDir = bgPath.Contains('/') ? bgPath[..bgPath.LastIndexOf('/')] : bgPath;
            string[] lgbNames = ["bg.lgb", "planmap.lgb", "planevent.lgb"];
            foreach (var lgbName in lgbNames)
            {
                var relPath = $"bg/{levelDir}/{lgbName}";
                var objects = Program.LoadLgbObjects(gameData, relPath);
                if (objects.Count == 0)
                    continue;

                loadedLgbs.Add(relPath);
                foreach (var (layerName, obj) in objects)
                {
                    var pos = Program.ToSys(obj.Transform.Translation);
                    var rot = Program.ToSys(obj.Transform.Rotation);
                    var scale = Program.ToSys(obj.Transform.Scale);
                    if (!Program.IsFinite(pos) || !Program.IsFinite(rot) || !Program.IsFinite(scale))
                        continue;

                    switch (obj.Object)
                    {
                        case LayerCommon.BGInstanceObject bg:
                            if ((int)bg.CollisionType == 0 && string.IsNullOrWhiteSpace(bg.CollisionAssetPath))
                                break;
                            bgObjects.Add(new TerrainBgObjectDto(
                                SourceLgb: lgbName,
                                LayerName: layerName,
                                InstanceId: obj.InstanceId,
                                Name: obj.Name ?? string.Empty,
                                AssetPath: bg.AssetPath ?? string.Empty,
                                CollisionAssetPath: bg.CollisionAssetPath ?? string.Empty,
                                CollisionType: bg.CollisionType.ToString(),
                                CollisionTypeId: (int)bg.CollisionType,
                                AttributeMask: bg.AttributeMask,
                                Attribute: bg.Attribute,
                                CollisionConfig: bg.CollisionConfig,
                                IsVisible: bg.IsVisible != 0,
                                Position: RoundVec(pos),
                                Rotation: RoundVec(rot),
                                Scale: RoundVec(scale)));
                            break;

                        case LayerCommon.CollisionBoxInstanceObject cb:
                            collisionBoxes.Add(new TerrainCollisionBoxDto(
                                SourceLgb: lgbName,
                                LayerName: layerName,
                                InstanceId: obj.InstanceId,
                                Name: obj.Name ?? string.Empty,
                                CollisionAssetPath: cb.CollisionAssetPath ?? string.Empty,
                                PushPlayerOut: cb.PushPlayerOut != 0,
                                AttributeMask: cb.AttributeMask,
                                Attribute: cb.Attribute,
                                TriggerBoxShape: cb.ParentData.TriggerBoxShape.ToString(),
                                Priority: cb.ParentData.Priority,
                                Enabled: cb.ParentData.Enabled != 0,
                                Position: RoundVec(pos),
                                Rotation: RoundVec(rot),
                                Scale: RoundVec(scale)));
                            break;

                        case LayerCommon.EnvLocationInstanceObject env:
                            envLocations.Add(new TerrainEnvLocationDto(
                                SourceLgb: lgbName,
                                LayerName: layerName,
                                InstanceId: obj.InstanceId,
                                Name: obj.Name ?? string.Empty,
                                ShAmbientLightAssetPath: env.SHAmbientLightAssetPath ?? string.Empty,
                                EnvMapAssetPath: env.EnvMapAssetPath ?? string.Empty,
                                Position: RoundVec(pos),
                                Rotation: RoundVec(rot),
                                Scale: RoundVec(scale)));
                            break;

                        case LayerCommon.EventRangeInstanceObject er:
                            eventRanges.Add(new TerrainEventRangeDto(
                                SourceLgb: lgbName,
                                LayerName: layerName,
                                InstanceId: obj.InstanceId,
                                Name: obj.Name ?? string.Empty,
                                TriggerBoxShape: er.ParentData.TriggerBoxShape.ToString(),
                                Priority: er.ParentData.Priority,
                                Enabled: er.ParentData.Enabled != 0,
                                Position: RoundVec(pos),
                                Rotation: RoundVec(rot),
                                Scale: RoundVec(scale)));
                            break;
                    }
                }
            }
        }

        string? dutyKey = null;
        uint? contentFinderConditionId = null;
        if (!string.IsNullOrWhiteSpace(dataDir))
        {
            var metaMap = Program.LoadDutyMetadata(dataDir);
            if (metaMap.TryGetValue(territoryId, out var meta))
            {
                dutyKey = meta.DutyKey;
                contentFinderConditionId = meta.ContentFinderConditionId;
            }
        }

        var candidateTileGroups = BuildCandidateTileGroups(bgObjects);

        var doc = new TerrainExtractDocumentDto(
            SchemaVersion: 1,
            TerritoryId: territoryId,
            ContentFinderConditionId: contentFinderConditionId,
            DutyKey: dutyKey,
            BgPath: bgPath,
            LevelDir: levelDir,
            LoadedLgbs: loadedLgbs,
            Summary: new TerrainSummaryDto(
                BgCollisionObjectCount: bgObjects.Count,
                CollisionBoxCount: collisionBoxes.Count,
                EnvLocationCount: envLocations.Count,
                EventRangeCount: eventRanges.Count,
                CandidateTileGroupCount: candidateTileGroups.Count),
            CandidateTileGroups: candidateTileGroups,
            BgCollisionObjects: bgObjects,
            CollisionBoxes: collisionBoxes,
            EnvLocations: envLocations,
            EventRanges: eventRanges);

        var json = JsonSerializer.Serialize(doc, WriteJsonOptions);
        if (!string.IsNullOrWhiteSpace(outPath))
        {
            FlowJsonOptions.WriteTextAtomic(outPath, json);
            Console.WriteLine($"[extract-terrain] T={territoryId} Bg='{bgPath}' bgCol={bgObjects.Count} colBox={collisionBoxes.Count} env={envLocations.Count} erange={eventRanges.Count} tileGroups={candidateTileGroups.Count} -> {outPath}");
        }
        else
        {
            Console.Out.WriteLine(json);
        }

        return 0;
    }

    /// <summary>对同 layer + 同 assetPath（或相近 scale 且 |ΔY| &lt;= 1.0f）且数量 &gt;= 4 的碰撞 BG 对象聚类。</summary>
    internal static List<CandidateTileGroupDto> BuildCandidateTileGroups(IReadOnlyList<TerrainBgObjectDto> bgObjects)
    {
        var groups = new List<CandidateTileGroupDto>();
        var consumed = new HashSet<int>();

        // 1) Primary pass: same layerName + same non-empty assetPath, split by Y bands (|ΔY| <= 1.0f).
        var byLayerAsset = bgObjects
            .Select((item, idx) => (Item: item, Index: idx))
            .Where(x => !string.IsNullOrWhiteSpace(x.Item.AssetPath))
            .GroupBy(x => (Layer: x.Item.LayerName.ToLowerInvariant(), Asset: x.Item.AssetPath.ToLowerInvariant()));

        foreach (var bucket in byLayerAsset.OrderBy(g => g.Key.Layer, StringComparer.Ordinal).ThenBy(g => g.Key.Asset, StringComparer.Ordinal))
        {
            var sorted = bucket.OrderBy(x => x.Item.Position.Y).ThenBy(x => x.Item.InstanceId).ToList();
            if (sorted.Count < MinCandidateTileGroupSize)
                continue;

            var yClusters = ClusterByElevation(sorted, x => x.Item.Position.Y);
            foreach (var cluster in yClusters)
            {
                if (cluster.Count < MinCandidateTileGroupSize)
                    continue;
                foreach (var x in cluster)
                    consumed.Add(x.Index);
                var first = cluster[0].Item;
                groups.Add(CreateTileGroup(
                    layerName: first.LayerName,
                    assetPath: first.AssetPath,
                    matchMode: "layer_asset",
                    items: cluster.Select(x => x.Item).ToList()));
            }
        }

        // 2) Secondary pass: remaining items in the same layer with similar scale and |ΔY| <= 1.0f.
        var byLayer = bgObjects
            .Select((item, idx) => (Item: item, Index: idx))
            .Where(x => !consumed.Contains(x.Index))
            .GroupBy(x => x.Item.LayerName.ToLowerInvariant());

        foreach (var layerBucket in byLayer.OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            var remaining = layerBucket.OrderBy(x => x.Item.Position.Y).ThenBy(x => x.Item.InstanceId).ToList();
            var usedLocal = new bool[remaining.Count];
            for (var i = 0; i < remaining.Count; i++)
            {
                if (usedLocal[i])
                    continue;

                var seed = remaining[i].Item;
                var cluster = new List<TerrainBgObjectDto> { seed };
                usedLocal[i] = true;

                for (var j = i + 1; j < remaining.Count; j++)
                {
                    if (usedLocal[j])
                        continue;
                    var cand = remaining[j].Item;
                    if (MathF.Abs(cand.Position.Y - seed.Position.Y) > SameElevationDeltaY)
                        continue;
                    if (!IsScaleClose(cand.Scale, seed.Scale))
                        continue;

                    cluster.Add(cand);
                    usedLocal[j] = true;
                }

                if (cluster.Count >= MinCandidateTileGroupSize)
                {
                    var distinctAssets = cluster.Select(c => c.AssetPath).Where(a => !string.IsNullOrEmpty(a)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                    var assetLabel = distinctAssets.Count == 1 ? distinctAssets[0] : "mixed";
                    groups.Add(CreateTileGroup(
                        layerName: seed.LayerName,
                        assetPath: assetLabel,
                        matchMode: "layer_scale_y",
                        items: cluster));
                }
            }
        }

        return groups
            .OrderByDescending(g => g.Count)
            .ThenBy(g => g.LayerName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(g => g.AssetPath, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static List<List<(TerrainBgObjectDto Item, int Index)>> ClusterByElevation(
        List<(TerrainBgObjectDto Item, int Index)> sortedByY,
        Func< (TerrainBgObjectDto Item, int Index), float> getY)
    {
        var clusters = new List<List<(TerrainBgObjectDto Item, int Index)>>();
        List<(TerrainBgObjectDto Item, int Index)>? current = null;
        var anchorY = 0f;

        foreach (var entry in sortedByY)
        {
            var y = getY(entry);
            if (current is null || MathF.Abs(y - anchorY) > SameElevationDeltaY)
            {
                current = [entry];
                anchorY = y;
                clusters.Add(current);
            }
            else
            {
                current.Add(entry);
            }
        }

        return clusters;
    }

    private static CandidateTileGroupDto CreateTileGroup(
        string layerName,
        string assetPath,
        string matchMode,
        List<TerrainBgObjectDto> items)
    {
        var minX = items.Min(i => i.Position.X);
        var maxX = items.Max(i => i.Position.X);
        var minY = items.Min(i => i.Position.Y);
        var maxY = items.Max(i => i.Position.Y);
        var avgY = items.Average(i => i.Position.Y);
        var minZ = items.Min(i => i.Position.Z);
        var maxZ = items.Max(i => i.Position.Z);

        var pitchX = EstimatePitch(items.Select(i => i.Position.X));
        var pitchZ = EstimatePitch(items.Select(i => i.Position.Z));

        var refs = items
            .OrderBy(i => i.Position.Z)
            .ThenBy(i => i.Position.X)
            .Select(i => new TileInstanceRefDto(i.InstanceId, i.Name, i.AssetPath, i.Position))
            .ToList();

        return new CandidateTileGroupDto(
            LayerName: layerName,
            AssetPath: assetPath,
            MatchMode: matchMode,
            Count: items.Count,
            MinX: Round3(minX),
            MaxX: Round3(maxX),
            MinZ: Round3(minZ),
            MaxZ: Round3(maxZ),
            MinY: Round3(minY),
            MaxY: Round3(maxY),
            AvgY: Round3(avgY),
            EstimatedPitchX: pitchX,
            EstimatedPitchZ: pitchZ,
            Instances: refs);
    }

    private static float? EstimatePitch(IEnumerable<float> coords)
    {
        var sorted = coords.OrderBy(v => v).ToList();
        if (sorted.Count < 2)
            return null;

        var unique = new List<float> { sorted[0] };
        for (var i = 1; i < sorted.Count; i++)
        {
            if (sorted[i] - unique[^1] > PitchDedupeTolerance)
                unique.Add(sorted[i]);
        }

        if (unique.Count < 2)
            return null;

        var deltas = new List<float>(unique.Count - 1);
        for (var i = 1; i < unique.Count; i++)
            deltas.Add(unique[i] - unique[i - 1]);
        deltas.Sort();

        return Round3(deltas[deltas.Count / 2]);
    }

    private static bool IsScaleClose(TerrainVec3Dto a, TerrainVec3Dto b) =>
        MathF.Abs(a.X - b.X) <= ScaleMatchTolerance
        && MathF.Abs(a.Y - b.Y) <= ScaleMatchTolerance
        && MathF.Abs(a.Z - b.Z) <= ScaleMatchTolerance;

    private static TerrainVec3Dto RoundVec(Vector3 v) => new(Round3(v.X), Round3(v.Y), Round3(v.Z));
    private static float Round3(float v) => MathF.Round(v, 3);

    internal sealed record TerrainVec3Dto(float X, float Y, float Z);

    internal sealed record TerrainBgObjectDto(
        string SourceLgb,
        string LayerName,
        uint InstanceId,
        string Name,
        string AssetPath,
        string CollisionAssetPath,
        string CollisionType,
        int CollisionTypeId,
        uint AttributeMask,
        uint Attribute,
        int CollisionConfig,
        bool IsVisible,
        TerrainVec3Dto Position,
        TerrainVec3Dto Rotation,
        TerrainVec3Dto Scale);

    internal sealed record TerrainCollisionBoxDto(
        string SourceLgb,
        string LayerName,
        uint InstanceId,
        string Name,
        string CollisionAssetPath,
        bool PushPlayerOut,
        uint AttributeMask,
        uint Attribute,
        string TriggerBoxShape,
        short Priority,
        bool Enabled,
        TerrainVec3Dto Position,
        TerrainVec3Dto Rotation,
        TerrainVec3Dto Scale);

    internal sealed record TerrainEnvLocationDto(
        string SourceLgb,
        string LayerName,
        uint InstanceId,
        string Name,
        string ShAmbientLightAssetPath,
        string EnvMapAssetPath,
        TerrainVec3Dto Position,
        TerrainVec3Dto Rotation,
        TerrainVec3Dto Scale);

    internal sealed record TerrainEventRangeDto(
        string SourceLgb,
        string LayerName,
        uint InstanceId,
        string Name,
        string TriggerBoxShape,
        short Priority,
        bool Enabled,
        TerrainVec3Dto Position,
        TerrainVec3Dto Rotation,
        TerrainVec3Dto Scale);

    internal sealed record TileInstanceRefDto(
        uint InstanceId,
        string Name,
        string AssetPath,
        TerrainVec3Dto Position);

    internal sealed record CandidateTileGroupDto(
        string LayerName,
        string AssetPath,
        string MatchMode,
        int Count,
        float MinX,
        float MaxX,
        float MinZ,
        float MaxZ,
        float MinY,
        float MaxY,
        float AvgY,
        float? EstimatedPitchX,
        float? EstimatedPitchZ,
        List<TileInstanceRefDto> Instances);

    internal sealed record TerrainSummaryDto(
        int BgCollisionObjectCount,
        int CollisionBoxCount,
        int EnvLocationCount,
        int EventRangeCount,
        int CandidateTileGroupCount);

    internal sealed record TerrainExtractDocumentDto(
        int SchemaVersion,
        uint TerritoryId,
        uint? ContentFinderConditionId,
        string? DutyKey,
        string BgPath,
        string LevelDir,
        List<string> LoadedLgbs,
        TerrainSummaryDto Summary,
        List<CandidateTileGroupDto> CandidateTileGroups,
        List<TerrainBgObjectDto> BgCollisionObjects,
        List<TerrainCollisionBoxDto> CollisionBoxes,
        List<TerrainEnvLocationDto> EnvLocations,
        List<TerrainEventRangeDto> EventRanges);
}
