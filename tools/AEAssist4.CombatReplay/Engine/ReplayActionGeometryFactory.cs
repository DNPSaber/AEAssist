using System.Collections.Concurrent;
using System.Text.Json;
using AEAssist4.ContentPacks;
using AEAssist4.Framework.MemApi;
using AEAssist4.Mechanics;
using AEAssist4.Simulator.Mocks;
using Lumina;
using Lumina.Data;
using LuminaAction = Lumina.Excel.Sheets.Action;
using LuminaOmen = Lumina.Excel.Sheets.Omen;

namespace AEAssist4.CombatReplay.Engine;

/// <summary>
/// 离线动作几何表填充器：
/// 旧版声明式 <c>mechanics/*.mechanics.json</c> 已由 C# <c>IEncounterScript</c> 取代；
/// 离线回放可经 <see cref="PopulateFromLuminaSqpack"/> 从本地 FFXIV sqpack 提取并缓存真实敌方动作几何与 Omen 辅助几何信息。
/// </summary>
public static class ReplayActionGeometryFactory
{
    private sealed record CachedLuminaData(
        Dictionary<uint, ActionGeometryInfo> Geometries,
        Dictionary<ushort, OmenGeometryInfo> OmenGeometries,
        Dictionary<ushort, float> OmenConeHalfAnglesRad);

    private static readonly ConcurrentDictionary<string, CachedLuminaData> LuminaCache =
        new(StringComparer.OrdinalIgnoreCase);

    private static volatile Dictionary<ushort, float>? _lastOmenConeHalfAngles;

    /// <summary>解析官方内容包 duties 根（&lt;root&gt;/Packs/_official/duties 或仓库 data/packs/_official/duties）。</summary>
    public static string? ResolveDutiesDirectory(string? explicitDir = null)
    {
        if (!string.IsNullOrWhiteSpace(explicitDir))
        {
            var full = Path.GetFullPath(explicitDir);
            // 显式传入包目录/Packs 根时经包内 static manifest/metadata 解析为 duties 根；否则视为已给定的 duties 根。
            return ContentPackLocator.TryResolveDutiesRootFromPack(full, out var packDutiesRoot)
                ? packDutiesRoot
                : full;
        }

        string[] startDirs = [Directory.GetCurrentDirectory(), AppContext.BaseDirectory];
        foreach (var start in startDirs)
        {
            var cursor = new DirectoryInfo(start);
            for (var depth = 0; depth < 8 && cursor is not null; depth++, cursor = cursor.Parent)
            {
                foreach (var packDirectory in new[]
                         {
                             Path.Combine(cursor.FullName, "Packs", "_official"),
                             Path.Combine(cursor.FullName, "data", "packs", "_official"),
                             Path.Combine(cursor.FullName, "_official"),
                         })
                {
                    var dutiesCandidate = Path.Combine(packDirectory, "duties");
                    if (File.Exists(Path.Combine(packDirectory, "pack.json"))
                        && File.Exists(Path.Combine(dutiesCandidate, "manifest.json")))
                        return dutiesCandidate;
                }
            }
        }

        return null;
    }

    /// <summary>
    /// 解析可用的本地 Lumina sqpack 目录：
    /// 显式参数 → <c>AE4_LUMINA_SQPACK</c> → <c>FFXIV_SQPACK_PATH</c> →
    /// <c>%APPDATA%\XIVLauncherCN\launcherConfigV3.json</c> / <c>%APPDATA%\XIVLauncher\launcherConfigV3.json</c>。
    /// </summary>
    public static string? ResolveLuminaSqpackPath(string? explicitSqpackPath)
        => ResolveLuminaSqpackPath(explicitSqpackPath, Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData));

    /// <summary>支持显式传入 AppData 目录的 sqpack 路径解析重载（供单元测试隔离使用）。</summary>
    public static string? ResolveLuminaSqpackPath(
        string? explicitSqpackPath,
        string? appDataDirectory,
        bool ignoreEnvironmentVariables = false)
    {
        var candidate = !string.IsNullOrWhiteSpace(explicitSqpackPath)
            ? explicitSqpackPath
            : (ignoreEnvironmentVariables ? null : Environment.GetEnvironmentVariable("AE4_LUMINA_SQPACK"));
        if (string.IsNullOrWhiteSpace(candidate) && !ignoreEnvironmentVariables)
            candidate = Environment.GetEnvironmentVariable("FFXIV_SQPACK_PATH");

        if (!string.IsNullOrWhiteSpace(candidate))
        {
            var full = Path.GetFullPath(candidate.Trim());
            return Directory.Exists(full) ? full : null;
        }

        if (string.IsNullOrWhiteSpace(appDataDirectory))
            return null;

        string[] configRelativePaths =
        [
            Path.Combine("XIVLauncherCN", "launcherConfigV3.json"),
            Path.Combine("XIVLauncher", "launcherConfigV3.json"),
        ];

        foreach (var rel in configRelativePaths)
        {
            var configPath = Path.Combine(appDataDirectory, rel);
            var sqpack = TryReadSqpackFromLauncherConfig(configPath);
            if (sqpack is not null)
                return sqpack;
        }

        return null;
    }

    private static string? TryReadSqpackFromLauncherConfig(string configPath)
    {
        if (!File.Exists(configPath))
            return null;

        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(configPath));
            if (doc.RootElement.ValueKind != JsonValueKind.Object
                || !doc.RootElement.TryGetProperty("GamePath", out var gpEl)
                || gpEl.ValueKind != JsonValueKind.String)
            {
                return null;
            }

            var gamePath = gpEl.GetString();
            if (string.IsNullOrWhiteSpace(gamePath))
                return null;

            var nested = Path.Combine(gamePath, "game", "sqpack");
            if (Directory.Exists(nested))
                return Path.GetFullPath(nested);

            var direct = Path.Combine(gamePath, "sqpack");
            if (Directory.Exists(direct))
                return Path.GetFullPath(direct);
        }
        catch
        {
            // 启动器配置损坏或无权限时静默跳过并回退。
        }

        return null;
    }

    /// <summary>从 Lumina <c>Omen.Path</c> 解析扇形半角（弧度），如 <c>gl_fan060_1bf</c> → 30°。</summary>
    public static bool TryParseConeHalfAngleFromOmenPath(string? path, out float halfAngleRad)
    {
        var parsed = OmenGeometryParser.Parse(path);
        halfAngleRad = parsed.ConeHalfAngleRad;
        return halfAngleRad > 0f;
    }

    /// <summary>从已缓存的 Lumina Omen 表查询指定 OmenId 的扇形半角（弧度）。</summary>
    public static bool TryGetOmenConeHalfAngleRad(ushort omenId, out float halfAngleRad)
    {
        halfAngleRad = 0f;
        if (omenId == 0)
            return false;

        var last = _lastOmenConeHalfAngles;
        if (last is not null && last.TryGetValue(omenId, out halfAngleRad))
            return true;

        foreach (var entry in LuminaCache.Values)
        {
            if (entry.OmenConeHalfAnglesRad.TryGetValue(omenId, out halfAngleRad))
                return true;
        }

        return false;
    }

    /// <summary>
    /// 从本地 FFXIV sqpack 提取所有非玩家动作（<c>CastType != 0</c>）的几何信息与 Omen 扇形半角并写入 <see cref="MockMemApiData"/>；
    /// 结果按规范化 sqpack 路径进程内缓存，多场/多职业回放只开启一次 sqpack。
    /// </summary>
    public static int PopulateFromLuminaSqpack(MockMemApiData data, string? explicitSqpackPath)
    {
        ArgumentNullException.ThrowIfNull(data);
        var sqpackPath = ResolveLuminaSqpackPath(explicitSqpackPath);
        if (sqpackPath is null)
            return 0;

        var cacheMiss = !LuminaCache.ContainsKey(sqpackPath);
        var cache = LuminaCache.GetOrAdd(sqpackPath, LoadFromSqpack);
        _lastOmenConeHalfAngles = cache.OmenConeHalfAnglesRad;
        if (cacheMiss && !string.IsNullOrWhiteSpace(explicitSqpackPath))
            Console.Error.WriteLine($"[CombatReplay] Lumina ActionGeometry loaded: count={cache.Geometries.Count}, omenCones={cache.OmenConeHalfAnglesRad.Count} from '{sqpackPath}'");

        foreach (var kv in cache.Geometries)
            data.SetActionGeometry(kv.Key, kv.Value);
        return cache.Geometries.Count;
    }

    private static CachedLuminaData LoadFromSqpack(string sqpackPath)
    {
        var geometries = new Dictionary<uint, ActionGeometryInfo>(16384);
        var omenGeometries = new Dictionary<ushort, OmenGeometryInfo>(512);
        var omenCones = new Dictionary<ushort, float>(128);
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
            Lumina.Excel.ExcelSheet<LuminaOmen>? omenSheet;
            try
            {
                omenSheet = gameData.GetExcelSheet<LuminaOmen>(lang);
            }
            catch
            {
                continue;
            }

            if (omenSheet is null)
                continue;

            foreach (var row in omenSheet)
            {
                if (row.RowId == 0u || row.RowId > ushort.MaxValue)
                    continue;
                var omenId = (ushort)row.RowId;
                var parsed = OmenGeometryParser.Parse(row.Path.ToString());
                if (parsed.HasOmenPath)
                    omenGeometries[omenId] = parsed;
                if (parsed.ConeHalfAngleRad > 0f)
                    omenCones[omenId] = parsed.ConeHalfAngleRad;
            }

            if (omenGeometries.Count > 0)
                break;
        }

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

                var omenId = (ushort)row.Omen.RowId;
                omenGeometries.TryGetValue(omenId, out var omenGeom);
                geometries[row.RowId] = new ActionGeometryInfo(
                    CastType: row.CastType,
                    EffectRange: row.EffectRange,
                    XAxisModifier: row.XAxisModifier,
                    Range: row.Range,
                    TargetArea: row.TargetArea,
                    OmenId: omenId,
                    ConeHalfAngleRad: omenGeom.ConeHalfAngleRad,
                    DonutInnerRatio: omenGeom.DonutInnerRatio,
                    IsBidirectionalRect: omenGeom.IsBidirectionalRect,
                    HasOmenPath: omenGeom.HasOmenPath);
            }

            if (geometries.Count > 0)
                return new CachedLuminaData(geometries, omenGeometries, omenCones);
        }

        return new CachedLuminaData(geometries, omenGeometries, omenCones);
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
