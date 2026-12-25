using System.Collections.Concurrent;
using AEAssist4.Framework.MemApi;
using AEAssist4.Mechanics;
using AEAssist4.Simulator.Mocks;
using Lumina;
using Lumina.Data;
using LuminaAction = Lumina.Excel.Sheets.Action;

namespace AEAssist4.CombatReplay.Engine;

/// <summary>
/// 离线动作几何表填充器：
/// 旧版声明式 <c>mechanics/*.mechanics.json</c> 已由 C# <c>IEncounterScript</c> 取代；
/// 离线回放可经 <see cref="PopulateFromLuminaSqpack"/> 从本地 FFXIV sqpack 提取并缓存真实敌方动作几何。
/// </summary>
internal static class ReplayActionGeometryFactory
{
    private static readonly ConcurrentDictionary<string, Dictionary<uint, ActionGeometryInfo>> LuminaGeometryCache =
        new(StringComparer.OrdinalIgnoreCase);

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

    /// <summary>解析可用的本地 Lumina sqpack 目录（显式参数 → <c>AE4_LUMINA_SQPACK</c> → <c>FFXIV_SQPACK_PATH</c>）。</summary>
    public static string? ResolveLuminaSqpackPath(string? explicitSqpackPath)
    {
        var candidate = !string.IsNullOrWhiteSpace(explicitSqpackPath)
            ? explicitSqpackPath
            : Environment.GetEnvironmentVariable("AE4_LUMINA_SQPACK");
        if (string.IsNullOrWhiteSpace(candidate))
            candidate = Environment.GetEnvironmentVariable("FFXIV_SQPACK_PATH");
        if (string.IsNullOrWhiteSpace(candidate))
            return null;

        var full = Path.GetFullPath(candidate.Trim());
        return Directory.Exists(full) ? full : null;
    }

    /// <summary>
    /// 从本地 FFXIV sqpack 提取所有非玩家动作（<c>CastType != 0</c>）的几何信息并写入 <see cref="MockMemApiData"/>；
    /// 结果按规范化 sqpack 路径进程内缓存，多场/多职业回放只开启一次 sqpack。
    /// </summary>
    public static int PopulateFromLuminaSqpack(MockMemApiData data, string? explicitSqpackPath)
    {
        ArgumentNullException.ThrowIfNull(data);
        var sqpackPath = ResolveLuminaSqpackPath(explicitSqpackPath);
        if (sqpackPath is null)
            return 0;

        var cacheMiss = !LuminaGeometryCache.ContainsKey(sqpackPath);
        var cache = LuminaGeometryCache.GetOrAdd(sqpackPath, LoadGeometriesFromSqpack);
        if (cacheMiss && !string.IsNullOrWhiteSpace(explicitSqpackPath))
            Console.Error.WriteLine($"[CombatReplay] Lumina ActionGeometry loaded: count={cache.Count} from '{sqpackPath}'");

        foreach (var kv in cache)
            data.SetActionGeometry(kv.Key, kv.Value);
        return cache.Count;
    }

    private static Dictionary<uint, ActionGeometryInfo> LoadGeometriesFromSqpack(string sqpackPath)
    {
        var result = new Dictionary<uint, ActionGeometryInfo>(16384);
        Language[] candidateLanguages =
        [
            Language.ChineseSimplified,
            Language.English,
            Language.Japanese,
            Language.None,
        ];

        var gameData = new GameData(sqpackPath, new LuminaOptions
        {
            DefaultExcelLanguage = Language.ChineseSimplified,
        });

        foreach (var lang in candidateLanguages)
        {
            Lumina.Excel.ExcelSheet<LuminaAction>? sheet;
            try
            {
                sheet = gameData.GetExcelSheet<LuminaAction>(lang);
            }
            catch
            {
                continue;
            }

            if (sheet is null)
                continue;

            foreach (var row in sheet)
            {
                if (row.RowId == 0u || row.IsPlayerAction || row.CastType == 0)
                    continue;

                result[row.RowId] = new ActionGeometryInfo(
                    CastType: row.CastType,
                    EffectRange: row.EffectRange,
                    XAxisModifier: row.XAxisModifier,
                    Range: row.Range,
                    TargetArea: row.TargetArea,
                    OmenId: (ushort)row.Omen.RowId);
            }

            if (result.Count > 0)
                return result;
        }

        return result;
    }

    /// <summary>
    /// 声明式机制 JSON 已移除，此方法返回 0；离线回放使用脚本自身注册或录制/Lumina 动作几何。
    /// </summary>
    public static int PopulateFromCatalog(MockMemApiData data, DutyDataCatalog catalog, uint territoryId = 0u)
    {
        _ = data;
        _ = catalog;
        _ = territoryId;
        return 0;
    }
}
