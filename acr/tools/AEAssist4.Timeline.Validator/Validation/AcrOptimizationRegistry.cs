using System.Reflection;
using System.Runtime.Loader;
using System.Text.Json;
using AEAssist4.CombatRoutine;

namespace AEAssist4.Timeline.Validator.Validation;

/// <summary>单个职业离线策略优化描述符（映射职业键、别名、目录名、命名空间、类前缀与上下文类型名）。</summary>
public sealed record OptimizationJobDescriptor(
    string Key,
    string[] Aliases,
    string FolderName,
    string Namespace,
    string ClassPrefix,
    string GcdContextType,
    string OgcdContextType);

/// <summary>
/// 全 23 个职业 ACR 优化注册表与约定式反射发现器：
/// 统一解析职业描述符、发现 <c>&lt;Job&gt;Tuning</c> 与 <c>&lt;Job&gt;ResidualOverride</c>、
/// 读取参数/残差特征元数据，并提供 BLM / MNK 内置兜底表与无锁程序集元数据加载。
/// </summary>
public static class AcrOptimizationRegistry
{
    private static readonly JsonDocumentOptions TuningJsonOptions = new()
    {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    /// <summary>全仓 23 个职业 ACR 的优化描述符表。</summary>
    public static readonly OptimizationJobDescriptor[] Descriptors =
    [
        new("mch", ["machinist"], "MachinistAI", "AEAssist.ACR.MachinistAI", "Machinist", "MachinistContext", "MachinistContext"),
        new("pct", ["pictomancer"], "PictomancerAI", "AEAssist.ACR.PictomancerAI", "Pictomancer", "PictomancerContext", "PictomancerContext"),
        new("war", ["warrior"], "WarriorAI", "AEAssist.ACR.WarriorAI", "Warrior", "WarriorGcdContext", "WarriorOgcdContext"),
        new("pld", ["paladin"], "PaladinAI", "AEAssist.ACR.PaladinAI", "Paladin", "PaladinGcdContext", "PaladinOgcdContext"),
        new("drk", ["darkknight", "dark-knight"], "DarkKnightAI", "AEAssist.ACR.DarkKnightAI", "DarkKnight", "DarkKnightGcdContext", "DarkKnightOgcdContext"),
        new("gnb", ["gunbreaker"], "GunbreakerAI", "AEAssist.ACR.GunbreakerAI", "Gunbreaker", "GunbreakerGcdContext", "GunbreakerOgcdContext"),
        new("whm", ["whitemage", "white-mage"], "WhiteMageAI", "AEAssist.ACR.WhiteMageAI", "WhiteMage", "WhiteMageContext", "WhiteMageContext"),
        new("sch", ["scholar"], "ScholarAI", "AEAssist.ACR.ScholarAI", "Scholar", "ScholarContext", "ScholarContext"),
        new("ast", ["astrologian"], "AstrologianAI", "AEAssist.ACR.AstrologianAI", "Astrologian", "AstrologianContext", "AstrologianContext"),
        new("sge", ["sage"], "SageAI", "AEAssist.ACR.SageAI", "Sage", "SageContext", "SageContext"),
        new("bard", ["brd"], "BardAI", "AEAssist.ACR.BardAI", "Bard", "AEAssist.ACR.BardAI.Core.BardContext", "AEAssist.ACR.BardAI.Core.BardContext"),
        new("dnc", ["dancer"], "DancerAI", "AEAssist.ACR.DancerAI", "Dancer", "DancerGcdContext", "DancerOgcdContext"),
        new("blm", ["blackmage", "black-mage"], "BlackMageAI", "AEAssist.ACR.BlackMageAI", "BlackMage", "BlackMageContext", "BlackMageContext"),
        new("smn", ["summoner"], "SummonerAI", "AEAssist.ACR.SummonerAI", "Summoner", "SummonerContext", "SummonerContext"),
        new("rdm", ["redmage", "red-mage"], "RedMageAI", "AEAssist.ACR.RedMageAI", "RedMage", "RedMageContext", "RedMageContext"),
        new("blu", ["bluemage", "blue-mage"], "BlueMageAI", "AEAssist.ACR.BlueMageAI", "BlueMage", "BlueMageGcdContext", "BlueMageOgcdContext"),
        new("bst", ["beastmaster"], "BeastmasterAI", "AEAssist.ACR.BeastmasterAI", "Beastmaster", "BeastmasterGcdContext", "BeastmasterOgcdContext"),
        new("mnk", ["monk"], "MonkAI", "AEAssist.ACR.MonkAI", "Monk", "MonkGcdContext", "MonkOgcdContext"),
        new("drg", ["dragoon"], "DragoonAI", "AEAssist.ACR.DragoonAI", "Dragoon", "DragoonGcdContext", "DragoonOgcdContext"),
        new("nin", ["ninja"], "NinjaAI", "AEAssist.ACR.NinjaAI", "Ninja", "NinjaGcdContext", "NinjaOgcdContext"),
        new("sam", ["samurai"], "SamuraiAI", "AEAssist.ACR.SamuraiAI", "Samurai", "SamuraiContext", "SamuraiContext"),
        new("rpr", ["reaper"], "ReaperAI", "AEAssist.ACR.ReaperAI", "Reaper", "ReaperGcdContext", "ReaperOgcdContext"),
        new("vpr", ["viper"], "ViperAI", "AEAssist.ACR.ViperAI", "Viper", "ViperContext", "ViperContext"),
    ];

    private static readonly Dictionary<string, OptimizationJobDescriptor> DescriptorByLookupKey = BuildLookupMap();

    /// <summary>黑魔法师内置 Route B 调参参数名表（18 项，兼容未显式导出静态元数据的历史版本）。</summary>
    internal static readonly string[] BlmTuningParameterNames =
    [
        "CycleBaselinePotencyPerGcd",
        "FirestarterTransitionBonus",
        "WindowSafetyMarginMs",
        "InstantFinisherWindowSlackMs",
        "HoldPolyForImminentBurstGcds",
        "PolyOvercapWindowGcds",
        "AmpSoonWindowGcds",
        "PolyDowntimeDumpMaxMs",
        "ThunderRefreshGcdMult",
        "ThunderMinSurviveSingleMs",
        "DeferThunderForFlareStarGcds",
        "MoveThunderMaxRemainingMs",
        "LeyLinesCapGuardMs",
        "LeyLinesMinUsefulFireGcds",
        "LeyLinesSpareChargeSlackMs",
        "LeyLinesEndFightDumpMs",
        "TripleCapGuardGcds",
        "PotionExpectedInMaxMs",
    ];

    /// <summary>黑魔法师内置 Route B 调参默认值向量（18 项）。</summary>
    internal static readonly double[] BlmTuningDefaults =
    [
        515.0,
        200.0,
        150.0,
        250.0,
        0.0,
        2.5,
        2.0,
        15_000.0,
        1.15,
        21_000.0,
        2.0,
        12_000.0,
        15_000.0,
        4.0,
        5_000.0,
        25_000.0,
        3.0,
        2_500.0,
    ];

    /// <summary>武僧内置 GCD 残差特征名表（51 项，与 <c>MonkResidualOverride.EvaluateGcdFeature</c> 索引 0..50 一一对应）。</summary>
    internal static readonly string[] MonkGcdFeatureNames =
    [
        "level",                      // 0
        "hits",                       // 1
        "within_melee",               // 2
        "melee_reachable",            // 3
        "pb_stacks",                  // 4
        "beast_chakra_count",         // 5
        "beast_all_same",             // 6
        "beast_all_distinct",         // 7
        "beast_has_opo",              // 8
        "beast_has_raptor",           // 9
        "beast_has_coeurl",           // 10
        "lunar_nadi",                 // 11
        "solar_nadi",                 // 12
        "blitz_rem_gcds",             // 13
        "has_formless",               // 14
        "in_opo_form",                // 15
        "in_raptor_form",             // 16
        "in_coeurl_form",             // 17
        "opo_fury",                   // 18
        "raptor_fury",                // 19
        "coeurl_fury",                // 20
        "chakra",                     // 21
        "fires_reply_gcds",           // 22
        "winds_reply_gcds",           // 23
        "rof_active",                 // 24
        "rof_rem_gcds",               // 25
        "rof_cd_gcds",                // 26
        "bh_active",                  // 27
        "hold_winds_for_rof",         // 28
        "fight_rem_gcds",             // 29
        "downtime_in_gcds",           // 30
        "burst_observed",             // 31
        "burst_active",               // 32
        "since_last_burst_gcds",      // 33
        "until_next_burst_gcds",      // 34
        "fires_reply_ready",          // 35
        "winds_reply_ready",          // 36
        "sss_ready",                  // 37
        "prefer_double_lunar",        // 38
        "need_solar_nadi",            // 39
        "pb_target_solar",            // 40
        "pb_missing_opo",             // 41
        "pb_missing_raptor",          // 42
        "pb_missing_coeurl",          // 43
        "need_opo_fury",              // 44
        "need_raptor_fury",           // 45
        "need_coeurl_fury",           // 46
        "reply_urgent",               // 47
        "in_burst_window",            // 48
        "near_fight_end_or_dt",       // 49
        "micro_rollout_pb_next_form", // 50
    ];

    /// <summary>武僧内置 oGCD 残差特征名表（42 项，与 <c>MonkResidualOverride.EvaluateOgcdFeature</c> 索引 0..41 一一对应）。</summary>
    internal static readonly string[] MonkOgcdFeatureNames =
    [
        "level",                      // 0
        "has_uptime",                 // 1
        "within_melee",               // 2
        "chakra",                     // 3
        "chakra_line_hits",           // 4
        "beast_chakra_count",         // 5
        "pb_stacks",                  // 6
        "pb_charges",                 // 7
        "pb_next_charge_gcds",        // 8
        "pb_ready",                   // 9
        "has_formless",               // 10
        "rof_active",                 // 11
        "rof_rem_gcds",               // 12
        "rof_cd_gcds",                // 13
        "rof_ready",                  // 14
        "bh_active",                  // 15
        "bh_cd_gcds",                 // 16
        "bh_ready",                   // 17
        "potion_ready",               // 18
        "gcd_rem_gcds",               // 19
        "can_complete_blitz_in_rof",  // 20
        "can_hold_pb_for_rof",        // 21
        "pb_pre_burst_window",        // 22
        "opo_fury",                   // 23
        "yield_chakra_for_burst",     // 24
        "wait_row_for_rof",           // 25
        "fight_rem_gcds",             // 26
        "downtime_in_gcds",           // 27
        "burst_observed",             // 28
        "burst_active",               // 29
        "since_last_burst_gcds",      // 30
        "until_next_burst_gcds",      // 31
        "allow_burst_window",         // 32
        "opener_settled",             // 33
        "wait_for_brotherhood",       // 34
        "wait_for_expected_support",  // 35
        "in_burst_window",            // 36
        "pb_charge_capping_soon",     // 37
        "pb_optimal_window",          // 38
        "chakra_spend_now",           // 39
        "row_good_window",            // 40
        "near_fight_end_or_dt",       // 41
    ];

    /// <summary>尝试按主职业键、别名或包目录名解析 <see cref="OptimizationJobDescriptor"/>。</summary>
    public static OptimizationJobDescriptor? TryResolveDescriptor(string? jobKey)
    {
        if (string.IsNullOrWhiteSpace(jobKey))
            return null;

        return DescriptorByLookupKey.TryGetValue(jobKey.Trim(), out var desc) ? desc : null;
    }

    /// <summary>按主职业键、别名或包目录名解析 <see cref="OptimizationJobDescriptor"/>；未匹配时抛出 <see cref="ArgumentException"/>。</summary>
    public static OptimizationJobDescriptor ResolveDescriptor(string jobKey) =>
        TryResolveDescriptor(jobKey)
        ?? throw new ArgumentException($"Unsupported job '{jobKey}'.", nameof(jobKey));

    /// <summary>武僧内置 Lane + ActionKey 到残差动作码的兜底映射。</summary>
    public static int ResolveMonkLaneAndActionCode(string lane, string actionKey)
    {
        var normLane = lane.Trim().ToLowerInvariant();
        var normKey = actionKey.Trim().ToLowerInvariant();

        if (normLane is "suppress-ogcd" or "suppress")
        {
            return normKey switch
            {
                "brotherhood" => -1,
                "riddle-of-fire" => -2,
                "potion" => -3,
                "steel-peak" or "chakra-spender" => -4,
                "riddle-of-wind" => -5,
                "perfect-balance" => -6,
                _ => throw new ArgumentException($"Unsupported suppress-ogcd action key '{actionKey}'."),
            };
        }

        if (normLane == "ogcd")
        {
            return normKey switch
            {
                "brotherhood" => 101,
                "riddle-of-fire" => 102,
                "potion" => 103,
                "steel-peak" => 104,
                "howling-fist" => 105,
                "riddle-of-wind" => 106,
                "perfect-balance" => 107,
                _ => throw new ArgumentException($"Unsupported MNK oGCD residual action key '{actionKey}'."),
            };
        }

        return normKey switch
        {
            "bootshine" => 1,
            "dragon-kick" => 2,
            "true-strike" => 3,
            "twin-snakes" => 4,
            "snap-punch" => 5,
            "demolish" => 6,
            "arm-of-the-destroyer" => 7,
            "four-point-fury" => 8,
            "rockbreaker" => 9,
            "fires-reply" => 10,
            "winds-reply" => 11,
            "six-sided-star" => 12,
            "phantom-rush" or "tornado-kick" => 13,
            "elixir-burst" or "elixir-field" => 14,
            "rising-phoenix" or "flint-strike" => 15,
            "celestial-revolution" => 16,
            "form-shift" => 17,
            "steeled-meditation" => 18,
            _ => throw new ArgumentException($"Unsupported MNK GCD residual action key '{actionKey}'."),
        };
    }

    /// <summary>约定式发现目标 ACR 程序集中的 <c>&lt;Job&gt;Tuning</c> 类型（要求包含静态 <c>SetValues(double[])</c>）。</summary>
    public static Type? ResolveTuningType(Assembly asm, OptimizationJobDescriptor desc)
    {
        ArgumentNullException.ThrowIfNull(asm);
        ArgumentNullException.ThrowIfNull(desc);

        var direct = asm.GetType($"{desc.Namespace}.{desc.ClassPrefix}Tuning", throwOnError: false);
        if (direct is not null && HasStaticSetValuesMethod(direct))
            return direct;

        foreach (var candidate in GetLoadableTypes(asm))
        {
            if (candidate.Name.EndsWith("Tuning", StringComparison.Ordinal) && HasStaticSetValuesMethod(candidate))
                return candidate;
        }

        return null;
    }

    /// <summary>尝试读取目标职业的静态调参元数据（<c>ParameterNames</c> 与 <c>DefaultValues</c>）；对 <c>blm</c> 回退内置表。</summary>
    public static bool TryReadTuningMetadata(
        Assembly? asm,
        OptimizationJobDescriptor desc,
        out string[] paramNames,
        out double[] defaults)
    {
        ArgumentNullException.ThrowIfNull(desc);

        if (asm is not null)
        {
            var tuningType = ResolveTuningType(asm, desc);
            if (tuningType is not null)
            {
                var names = TryReadStaticStringSequence(tuningType, "ParameterNames");
                var defs = TryReadStaticDoubleSequence(tuningType, "DefaultValues");
                if (names is not null && defs is not null)
                {
                    paramNames = names;
                    defaults = defs;
                    return true;
                }
            }
        }

        if (string.Equals(desc.Key, "blm", StringComparison.OrdinalIgnoreCase))
        {
            paramNames = (string[])BlmTuningParameterNames.Clone();
            defaults = (double[])BlmTuningDefaults.Clone();
            return true;
        }

        paramNames = [];
        defaults = [];
        return false;
    }

    /// <summary>约定式发现目标 ACR 程序集中的 <c>&lt;Job&gt;ResidualOverride</c> 类型（要求包含静态 <c>SetCandidateRules</c>）。</summary>
    public static Type? ResolveResidualOverrideType(Assembly asm, OptimizationJobDescriptor desc)
    {
        ArgumentNullException.ThrowIfNull(asm);
        ArgumentNullException.ThrowIfNull(desc);

        var direct = asm.GetType($"{desc.Namespace}.{desc.ClassPrefix}ResidualOverride", throwOnError: false);
        if (direct is not null && HasStaticSetCandidateRulesMethod(direct))
            return direct;

        foreach (var candidate in GetLoadableTypes(asm))
        {
            if (candidate.Name.EndsWith("ResidualOverride", StringComparison.Ordinal) && HasStaticSetCandidateRulesMethod(candidate))
                return candidate;
        }

        return null;
    }

    /// <summary>解析目标职业的残差特征名表与动作编码器；优先读取 <c>&lt;Job&gt;ResidualOverride</c> 静态成员，对 <c>mnk</c> 回退内置表。</summary>
    public static (string[] GcdFeatures, string[] OgcdFeatures, Func<string, string, int> ResolveCode) ResolveResidualMetadata(
        Assembly? asm,
        OptimizationJobDescriptor desc)
    {
        ArgumentNullException.ThrowIfNull(desc);

        string[]? gcdFeatures = null;
        string[]? ogcdFeatures = null;
        Func<string, string, int>? resolveCode = null;

        if (asm is not null)
        {
            var overrideType = ResolveResidualOverrideType(asm, desc);
            if (overrideType is not null)
            {
                gcdFeatures = TryReadStaticStringSequence(overrideType, "GcdFeatureNames");
                ogcdFeatures = TryReadStaticStringSequence(overrideType, "OgcdFeatureNames");

                var resolveMethod = overrideType.GetMethod(
                    "ResolveLaneAndActionCode",
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static,
                    binder: null,
                    types: [typeof(string), typeof(string)],
                    modifiers: null);
                if (resolveMethod is not null && resolveMethod.ReturnType == typeof(int))
                {
                    resolveCode = (lane, actionKey) =>
                    {
                        try
                        {
                            return (int)resolveMethod.Invoke(null, [lane, actionKey])!;
                        }
                        catch (TargetInvocationException tie) when (tie.InnerException is not null)
                        {
                            throw tie.InnerException;
                        }
                    };
                }
            }
        }

        if (string.Equals(desc.Key, "mnk", StringComparison.OrdinalIgnoreCase))
        {
            gcdFeatures ??= (string[])MonkGcdFeatureNames.Clone();
            ogcdFeatures ??= (string[])MonkOgcdFeatureNames.Clone();
            resolveCode ??= ResolveMonkLaneAndActionCode;
        }

        gcdFeatures ??= [];
        ogcdFeatures ??= [];
        resolveCode ??= (_, _) => throw new InvalidOperationException(
            $"Job '{desc.Key}' does not expose '{desc.ClassPrefix}ResidualOverride.ResolveLaneAndActionCode(string, string)'.");

        return (gcdFeatures, ogcdFeatures, resolveCode);
    }

    /// <summary>
    /// 加载 Route B 调参 JSON：
    /// 1) 若为数组 <c>[...]</c> 或包含 <c>"values": [...]</c> 的对象，按原数组长度返回，不做固定维度截断；
    /// 2) 若为键值映射对象，则按 <see cref="TryReadTuningMetadata"/> 的参数名表填充默认向量后返回。
    /// </summary>
    public static double[] LoadTuningValues(string path, string jobKey, Assembly? asm = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var desc = ResolveDescriptor(jobKey);

        var json = File.ReadAllText(path);
        using var doc = JsonDocument.Parse(json, TuningJsonOptions);
        var root = doc.RootElement;

        if (root.ValueKind == JsonValueKind.Array)
            return ReadDoubleArray(root);

        if (root.ValueKind == JsonValueKind.Object)
        {
            foreach (var prop in root.EnumerateObject())
            {
                if (string.Equals(prop.Name, "values", StringComparison.OrdinalIgnoreCase)
                    && prop.Value.ValueKind == JsonValueKind.Array)
                {
                    return ReadDoubleArray(prop.Value);
                }
            }

            if (!TryReadTuningMetadata(asm, desc, out var paramNames, out var defaults))
            {
                throw new InvalidOperationException(
                    $"Cannot resolve named tuning parameters for job '{desc.Key}' from '{path}': " +
                    $"'{desc.ClassPrefix}Tuning' does not expose ParameterNames/DefaultValues metadata, " +
                    "and the JSON is neither an array nor an object with a 'values' array.");
            }

            var result = (double[])defaults.Clone();
            foreach (var prop in root.EnumerateObject())
            {
                for (var i = 0; i < paramNames.Length && i < result.Length; i++)
                {
                    if (string.Equals(paramNames[i], prop.Name, StringComparison.OrdinalIgnoreCase))
                    {
                        result[i] = prop.Value.GetDouble();
                        break;
                    }
                }
            }

            return result;
        }

        throw new FormatException($"Invalid tuning JSON format in '{path}'.");
    }

    /// <summary>
    /// 通过内存字节流向可回收 <see cref="PackageAssemblyLoadContext"/> 加载指定职业的 ACR 包程序集以读取静态元数据；
    /// 全程不锁定磁盘 DLL/PDB 文件，调用方读取完毕后可经 <see cref="AssemblyLoadContext.GetLoadContext"/> 卸载。
    /// </summary>
    public static Assembly? TryLoadJobPackageAssembly(string? explicitAcrDir, OptimizationJobDescriptor desc)
    {
        ArgumentNullException.ThrowIfNull(desc);

        var resolvedAcrDir = CapabilitiesCommand.TryResolveAcrDirectory(explicitAcrDir);
        if (resolvedAcrDir is null)
            return null;

        var jobFolder = ResolveJobFolder(resolvedAcrDir, desc.FolderName);
        if (jobFolder is null)
            return null;

        var entryDll = Path.Combine(jobFolder, $"{desc.FolderName}.dll");
        if (!File.Exists(entryDll))
            return null;

        var sessionKey = PackageSessionKey.Create(desc.FolderName);
        var alc = new PackageAssemblyLoadContext(entryDll, sessionKey);
        try
        {
            using var dllStream = new MemoryStream(File.ReadAllBytes(entryDll), writable: false);
            var pdbPath = Path.ChangeExtension(entryDll, ".pdb");
            if (File.Exists(pdbPath))
            {
                using var pdbStream = new MemoryStream(File.ReadAllBytes(pdbPath), writable: false);
                return alc.LoadFromStream(dllStream, pdbStream);
            }

            return alc.LoadFromStream(dllStream);
        }
        catch
        {
            alc.Unload();
            return null;
        }
    }

    private static Dictionary<string, OptimizationJobDescriptor> BuildLookupMap()
    {
        var map = new Dictionary<string, OptimizationJobDescriptor>(StringComparer.OrdinalIgnoreCase);
        foreach (var desc in Descriptors)
        {
            map[desc.Key] = desc;
            map[desc.FolderName] = desc;
            foreach (var alias in desc.Aliases)
                map[alias] = desc;
        }

        return map;
    }

    private static string? ResolveJobFolder(string acrDir, string folderName)
    {
        var selfName = Path.GetFileName(Path.TrimEndingDirectorySeparator(acrDir));
        if (string.Equals(selfName, folderName, StringComparison.OrdinalIgnoreCase)
            && File.Exists(Path.Combine(acrDir, $"{folderName}.dll")))
        {
            return acrDir;
        }

        var candidate = Path.Combine(acrDir, folderName);
        return File.Exists(Path.Combine(candidate, $"{folderName}.dll")) ? candidate : null;
    }

    private static bool HasStaticSetValuesMethod(Type type) =>
        type.GetMethod(
            "SetValues",
            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static,
            binder: null,
            types: [typeof(double[])],
            modifiers: null) is not null;

    private static bool HasStaticSetCandidateRulesMethod(Type type) =>
        type.GetMethod(
            "SetCandidateRules",
            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static,
            binder: null,
            types: [typeof(int[]), typeof(int[]), typeof(int[]), typeof(int[]), typeof(float[])],
            modifiers: null) is not null;

    private static Type[] GetLoadableTypes(Assembly asm)
    {
        try
        {
            return asm.GetTypes();
        }
        catch (ReflectionTypeLoadException ex)
        {
            return ex.Types.Where(static t => t is not null).ToArray()!;
        }
    }

    private static object? TryReadStaticMemberValue(Type type, string memberName)
    {
        const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
        var prop = type.GetProperty(memberName, flags);
        if (prop is not null && prop.GetIndexParameters().Length == 0)
            return prop.GetValue(null);

        var field = type.GetField(memberName, flags);
        return field?.GetValue(null);
    }

    private static string[]? TryReadStaticStringSequence(Type type, string memberName)
    {
        var value = TryReadStaticMemberValue(type, memberName);
        return value switch
        {
            string[] arr => (string[])arr.Clone(),
            IReadOnlyList<string> list => [.. list],
            _ => null,
        };
    }

    private static double[]? TryReadStaticDoubleSequence(Type type, string memberName)
    {
        var value = TryReadStaticMemberValue(type, memberName);
        return value switch
        {
            double[] arr => (double[])arr.Clone(),
            IReadOnlyList<double> list => [.. list],
            _ => null,
        };
    }

    private static double[] ReadDoubleArray(JsonElement arrayElement)
    {
        var list = new List<double>(arrayElement.GetArrayLength());
        foreach (var item in arrayElement.EnumerateArray())
            list.Add(item.GetDouble());
        return [.. list];
    }
}
