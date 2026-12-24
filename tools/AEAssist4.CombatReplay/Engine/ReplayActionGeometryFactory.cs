using AEAssist4.Framework.MemApi;
using AEAssist4.Mechanics;
using AEAssist4.Simulator.Mocks;

namespace AEAssist4.CombatReplay.Engine;

/// <summary>
/// 离线动作几何表填充器：
/// 从仓库或运行目录的 <c>data/duties/mechanics/*.mechanics.json</c> 提取真实动作几何并写入 <see cref="MockMemApiData"/>，
/// 彻底消灭 <c>EmptyActionGeometryData</c>，确保离线 <c>AutoHazardSensor</c> 与真机几何语义对齐。
/// </summary>
internal static class ReplayActionGeometryFactory
{
    /// <summary>解析默认 <c>data/duties</c> 或运行目录 <c>Duties</c> 路径。</summary>
    public static string? ResolveDutiesDirectory(string? explicitDir = null)
    {
        if (!string.IsNullOrWhiteSpace(explicitDir))
            return Path.GetFullPath(explicitDir);

        string[] startDirs = [Directory.GetCurrentDirectory(), AppContext.BaseDirectory];
        foreach (var start in startDirs)
        {
            var cursor = new DirectoryInfo(start);
            for (var depth = 0; depth < 8 && cursor is not null; depth++, cursor = cursor.Parent)
            {
                var dataCandidate = Path.Combine(cursor.FullName, "data", "duties");
                if (File.Exists(Path.Combine(dataCandidate, "manifest.json")))
                    return dataCandidate;

                var runtimeCandidate = Path.Combine(cursor.FullName, "Duties");
                if (File.Exists(Path.Combine(runtimeCandidate, "manifest.json")))
                    return runtimeCandidate;
            }
        }

        return null;
    }

    /// <summary>从 <see cref="DutyDataCatalog"/> 填充 <see cref="MockMemApiData"/> 动作几何表。</summary>
    public static int PopulateFromCatalog(MockMemApiData data, DutyDataCatalog catalog, uint territoryId = 0u)
    {
        var count = 0;
        if (territoryId != 0u && catalog.TryGetByTerritoryId(territoryId, out var bundle) && bundle.Mechanics is not null)
        {
            count += PopulateDocument(data, bundle.Mechanics);
            return count;
        }

        if (catalog.Manifest is null)
            return 0;

        foreach (var entry in catalog.Manifest.Entries)
        {
            if (catalog.TryGetByDutyKey(entry.DutyKey, out var duty) && duty.Mechanics is not null)
                count += PopulateDocument(data, duty.Mechanics);
        }

        return count;
    }

    private static int PopulateDocument(MockMemApiData data, DutyMechanicsDocument doc)
    {
        var count = 0;
        count += PopulateRules(data, doc.GlobalRules);
        foreach (var stage in doc.Stages)
            count += PopulateRules(data, stage.Rules);
        return count;
    }

    private static int PopulateRules(MockMemApiData data, IReadOnlyList<MechanicRuleDef> rules)
    {
        var added = 0;
        for (var i = 0; i < rules.Count; i++)
        {
            var rule = rules[i];
            if (rule.Trigger.Id == 0u || rule.Action != MechanicActionKind.Hazard)
                continue;
            if (!float.IsFinite(rule.Param1) || rule.Param1 <= 0f)
                continue;

            byte castType = rule.Shape switch
            {
                MechanicShapeKind.Circle => 2,
                MechanicShapeKind.Cone => 3,
                MechanicShapeKind.Rect => 4,
                MechanicShapeKind.Cross => 8,
                MechanicShapeKind.Donut => 10,
                _ => 2,
            };

            var range = (byte)Math.Clamp(MathF.Round(rule.Param1), 1f, byte.MaxValue);
            byte xMod;
            if (rule.Shape is MechanicShapeKind.Rect or MechanicShapeKind.Cross)
                xMod = float.IsFinite(rule.Param2) ? (byte)Math.Clamp(MathF.Round(rule.Param2 * 2f), 1f, byte.MaxValue) : (byte)0;
            else if (rule.Shape == MechanicShapeKind.Donut)
                xMod = float.IsFinite(rule.Param2) && rule.Param2 > 0f ? (byte)Math.Clamp(MathF.Round(rule.Param2), 1f, byte.MaxValue) : (byte)0;
            else
                xMod = 0;

            data.SetActionGeometry(rule.Trigger.Id, new ActionGeometryInfo(castType, range, xMod));
            added++;
        }

        return added;
    }
}
