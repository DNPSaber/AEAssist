using System.Reflection;
using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;

namespace AEAssist4.Timeline.Validator.Studio;

/// <summary>
/// Studio 多语言游戏词典与内置职业动作键映射加载器：
/// 优先从内容包 <c>Packs/_official/timeline/i18n/game-dict.json</c> 与其他包 <c>Packs/&lt;packId&gt;/timeline/i18n/game-dict.json</c> 读取，
/// 缺失时回退工具目录旁副本及内嵌资源 <c>AEAssist4.Timeline.Validator.Studio.game-dict.json</c>；
/// 同时从 <see cref="JobCatalog"/> 所属程序集扫描各职业 <see cref="ActionCatalog"/> 提供零 ACR 目录依赖的动作键映射。
/// </summary>
internal static class StudioGameDictionaryLoader
{
    private const string EmbeddedResourceName = "AEAssist4.Timeline.Validator.Studio.game-dict.json";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    private static readonly IReadOnlyDictionary<string, string> JobNamespaceToAcrId =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Astrologian"] = "ai.ast",
            ["Bard"] = "ai.bard",
            ["Beastmaster"] = "ai.bst",
            ["BlackMage"] = "ai.blm",
            ["BlueMage"] = "ai.blu",
            ["Dancer"] = "ai.dnc",
            ["DarkKnight"] = "ai.drk",
            ["Dragoon"] = "ai.drg",
            ["Gunbreaker"] = "ai.gnb",
            ["Machinist"] = "ai.mch",
            ["Monk"] = "ai.mnk",
            ["Ninja"] = "ai.nin",
            ["Paladin"] = "ai.pld",
            ["Pictomancer"] = "ai.pct",
            ["Reaper"] = "ai.rpr",
            ["RedMage"] = "ai.rdm",
            ["Sage"] = "ai.sge",
            ["Samurai"] = "ai.sam",
            ["Scholar"] = "ai.sch",
            ["Summoner"] = "ai.smn",
            ["Viper"] = "ai.vpr",
            ["Warrior"] = "ai.war",
            ["WhiteMage"] = "ai.whm",
        };

    private static readonly Lazy<StudioGameDictionary?> EmbeddedDict = new(LoadEmbeddedDictionary);
    private static readonly Lazy<IReadOnlyDictionary<string, IReadOnlyDictionary<string, uint>>> BuiltinActionKeys = new(ScanBuiltinJobActionKeys);

    /// <summary>按内容包优先级加载 <c>game-dict.json</c>（用户 Packs → 内置 Packs → 程序集目录 → 内嵌副本）。</summary>
    public static StudioGameDictionary? Load(string? packsDir = null, string? bundledPacksDir = null)
    {
        var candidates = new List<string>();
        AddPackDictionaryCandidates(candidates, packsDir);
        AddPackDictionaryCandidates(candidates, bundledPacksDir);

        candidates.Add(Path.Combine(AppContext.BaseDirectory, "i18n", "game-dict.json"));
        candidates.Add(Path.Combine(AppContext.BaseDirectory, "game-dict.json"));

        foreach (var path in candidates)
        {
            if (!File.Exists(path))
                continue;
            try
            {
                var parsed = JsonSerializer.Deserialize<StudioGameDictionary>(File.ReadAllText(path), JsonOptions);
                if (parsed is not null)
                    return parsed;
            }
            catch
            {
            }
        }

        return EmbeddedDict.Value;
    }

    private static void AddPackDictionaryCandidates(List<string> candidates, string? packsRoot)
    {
        if (string.IsNullOrWhiteSpace(packsRoot))
            return;

        // 官方包优先，其后按名称枚举用户/其他包；每个包的时间轴词典位于 <pack>/timeline/i18n/。
        candidates.Add(Path.Combine(StudioPackLayout.GetTimelineDirectory(packsRoot, StudioPackLayout.OfficialPackId), StudioPackLayout.I18nFolderName, "game-dict.json"));
        try
        {
            if (Directory.Exists(packsRoot))
            {
                foreach (var packDir in Directory.EnumerateDirectories(packsRoot).OrderBy(static p => p, StringComparer.OrdinalIgnoreCase))
                {
                    var packId = Path.GetFileName(packDir);
                    if (string.IsNullOrEmpty(packId) || packId.StartsWith('.') || StudioPackLayout.IsOfficialPackId(packId))
                        continue;
                    candidates.Add(Path.Combine(StudioPackLayout.GetTimelineDirectory(packsRoot, packId), StudioPackLayout.I18nFolderName, "game-dict.json"));
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    /// <summary>返回从 <c>AEAssist4.Jobs</c> 内置 <c>*Actions.Catalog</c> 扫描出的 <c>acrId → actionKey → canonicalActionId</c> 映射。</summary>
    public static IReadOnlyDictionary<string, IReadOnlyDictionary<string, uint>> GetBuiltinActionKeys()
        => BuiltinActionKeys.Value;

    /// <summary>尝试从词典查询技能 ID 的双语名称映射。</summary>
    public static IReadOnlyDictionary<string, string>? TryGetActionI18n(StudioGameDictionary? dict, uint actionId)
    {
        if (dict is null || actionId == 0)
            return null;

        return dict.Actions.TryGetValue(actionId.ToString(System.Globalization.CultureInfo.InvariantCulture), out var map) && map.Count > 0
            ? map
            : null;
    }

    /// <summary>尝试从词典查询副本（优先 <paramref name="contentId"/>，回退 <paramref name="territoryId"/>）的双语名称映射。</summary>
    public static IReadOnlyDictionary<string, string>? TryGetEncounterI18n(StudioGameDictionary? dict, uint? territoryId, uint? contentId)
    {
        if (dict is null)
            return null;

        if (contentId is > 0 && dict.Contents.TryGetValue(contentId.Value.ToString(System.Globalization.CultureInfo.InvariantCulture), out var cMap) && cMap.Count > 0)
            return cMap;

        if (territoryId is > 0 && dict.Territories.TryGetValue(territoryId.Value.ToString(System.Globalization.CultureInfo.InvariantCulture), out var tMap) && tMap.Count > 0)
            return tMap;

        return null;
    }

    /// <summary>尝试从词典查询目标实体（<paramref name="dataId"/>）的双语名称映射。</summary>
    public static IReadOnlyDictionary<string, string>? TryGetTargetI18n(StudioGameDictionary? dict, uint dataId)
    {
        if (dict is null || dataId == 0)
            return null;

        if (!dict.Targets.TryGetValue(dataId.ToString(System.Globalization.CultureInfo.InvariantCulture), out var entry))
            return null;

        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        if (!string.IsNullOrWhiteSpace(entry.ZhCn))
            map[TimelineLocale.ZhCn] = entry.ZhCn!;
        if (!string.IsNullOrWhiteSpace(entry.En))
            map[TimelineLocale.En] = entry.En!;
        return map.Count > 0 ? map : null;
    }

    /// <summary>尝试从词典查询目标实体（<paramref name="dataId"/>）的 <c>BNpcNameId</c>。</summary>
    public static uint? TryGetTargetBnpcNameId(StudioGameDictionary? dict, uint dataId)
    {
        if (dict is null || dataId == 0)
            return null;

        return dict.Targets.TryGetValue(dataId.ToString(System.Globalization.CultureInfo.InvariantCulture), out var entry)
            && entry.BnpcNameId is > 0
            ? entry.BnpcNameId
            : null;
    }

    /// <summary>尝试从词典查询目标实体（<paramref name="dataId"/>）的规范英文或中文名。</summary>
    public static string? TryGetTargetName(StudioGameDictionary? dict, uint dataId)
    {
        if (dict is null || dataId == 0)
            return null;

        if (!dict.Targets.TryGetValue(dataId.ToString(System.Globalization.CultureInfo.InvariantCulture), out var entry))
            return null;

        if (!string.IsNullOrWhiteSpace(entry.En))
            return entry.En;
        return !string.IsNullOrWhiteSpace(entry.ZhCn) ? entry.ZhCn : null;
    }

    /// <summary>尝试从词典查询职业（<paramref name="acrId"/>）的中文与英文名称。</summary>
    public static (string? ZhCn, string? En) TryGetJobNames(StudioGameDictionary? dict, string? acrId)
    {
        if (dict is null || string.IsNullOrWhiteSpace(acrId))
            return (null, null);

        return dict.Jobs.TryGetValue(acrId, out var entry)
            ? (entry.ZhCn, entry.En)
            : (null, null);
    }

    private static StudioGameDictionary? LoadEmbeddedDictionary()
    {
        try
        {
            var asm = typeof(StudioGameDictionaryLoader).Assembly;
            using var stream = asm.GetManifestResourceStream(EmbeddedResourceName);
            if (stream is null)
                return null;
            return JsonSerializer.Deserialize<StudioGameDictionary>(stream, JsonOptions);
        }
        catch
        {
            return null;
        }
    }

    private static IReadOnlyDictionary<string, IReadOnlyDictionary<string, uint>> ScanBuiltinJobActionKeys()
    {
        var result = new Dictionary<string, IReadOnlyDictionary<string, uint>>(StringComparer.Ordinal);
        try
        {
            var jobsAsm = typeof(JobCatalog).Assembly;
            foreach (var type in jobsAsm.GetTypes())
            {
                if (!type.Name.EndsWith("Actions", StringComparison.Ordinal))
                    continue;

                var jobSegment = type.Namespace?.Split('.').LastOrDefault();
                if (string.IsNullOrEmpty(jobSegment) || !JobNamespaceToAcrId.TryGetValue(jobSegment, out var acrId))
                    continue;

                var catalogField = type.GetField("Catalog", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                if (catalogField?.GetValue(null) is not ActionCatalog catalog)
                    continue;

                var map = new Dictionary<string, uint>(StringComparer.Ordinal);
                foreach (var entry in catalog.Entries)
                {
                    if (entry.CanonicalId > 0 && !string.IsNullOrWhiteSpace(entry.Key.Value))
                        map[entry.Key.Value] = entry.CanonicalId;
                }

                if (map.Count > 0)
                    result[acrId] = map;
            }
        }
        catch
        {
        }

        return result;
    }
}
