using System.Diagnostics.CodeAnalysis;
using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist.ACR.SamuraiAI.SamuraiPolicy;
using static AEAssist4.Jobs.Samurai.SamuraiActions;
using static AEAssist4.Jobs.Samurai.SamuraiJobFacts;

namespace AEAssist.ACR.SamuraiAI;

/// <summary>
/// 武士残差候选规则热加载与零分配求值器：
/// 供离线 <c>eval-worker</c> / <c>optimize-acr</c> 通过纯基元数组注入候选残差规则，并在未激活时零开销直通。
/// </summary>
[SuppressMessage("AEAssist4", "AEAS0011", Justification = "Offline eval-worker candidate rule override seam; initialized once before combat enable on the framework thread.")]
internal static class SamuraiResidualOverride
{
    private static int _ruleCount;
    private static bool _hasSuppressRules;
    private static int[] _laneAndActionCodes = [];
    private static int[] _rulePredCounts = [];
    private static int[] _featIdx = [];
    private static int[] _ops = [];
    private static float[] _thresholds = [];

    /// <summary>武士 GCD 残差特征名表（与 <see cref="EvaluateGcdFeature"/> 索引 0..33 一一对应）。</summary>
    public static readonly string[] GcdFeatureNames =
    [
        "level",                  // 0
        "circle_hits",            // 1
        "goken_hits",             // 2
        "within_melee",           // 3
        "melee_reach",            // 4
        "distance_yalms",         // 5
        "kenki",                  // 6
        "effective_kenki",        // 7
        "meditation",             // 8
        "sen_count",              // 9
        "sen_mask",               // 10
        "kaeshi_code",            // 11
        "has_meikyo",             // 12
        "has_tendo",              // 13
        "has_fugetsu",            // 14
        "has_fuka",               // 15
        "fugetsu_rem_gcds",       // 16
        "fuka_rem_gcds",          // 17
        "ogi_ready_rem_gcds",     // 18
        "higanbana_rem_gcds",     // 19
        "has_enhanced_enpi",      // 20
        "combo_step",             // 21
        "in_own_burst",           // 22
        "raid_rem_gcds",          // 23
        "raid_expected_in_gcds",  // 24
        "expected_soon",          // 25
        "fight_rem_gcds",         // 26
        "downtime_in_gcds",       // 27
        "dump_before_end",        // 28
        "downtime_soon",          // 29
        "is_moving",              // 30
        "needs_higanbana",        // 31
        "meikyo_charges",         // 32
        "ikishoten_cd_gcds",      // 33
    ];

    /// <summary>武士 oGCD 残差特征名表（与 <see cref="EvaluateOgcdFeature"/> 索引 0..33 一一对应）。</summary>
    public static readonly string[] OgcdFeatureNames =
    [
        "level",                  // 0
        "within_melee",           // 1
        "melee_reach",            // 2
        "distance_yalms",         // 3
        "circle_hits",            // 4
        "goken_hits",             // 5
        "kenki",                  // 6
        "effective_kenki",        // 7
        "next_gcd_kenki_gain",    // 8
        "will_kenki_overcap",     // 9
        "meditation",             // 10
        "sen_count",              // 11
        "has_meikyo",             // 12
        "has_tendo",              // 13
        "has_fugetsu",            // 14
        "has_fuka",               // 15
        "has_zanshin_ready",      // 16
        "zanshin_rem_gcds",       // 17
        "has_ogi_ready",          // 18
        "meikyo_charges",         // 19
        "meikyo_time_to_cap_gcds",// 20
        "ikishoten_cd_gcds",      // 21
        "senei_cd_gcds",          // 22
        "in_own_burst",           // 23
        "raid_rem_gcds",          // 24
        "raid_expected_in_gcds",  // 25
        "expected_soon",          // 26
        "has_party_buffer",       // 27
        "gcd_rem_gcds",           // 28
        "fight_rem_gcds",         // 29
        "downtime_in_gcds",       // 30
        "is_moving",              // 31
        "potion_ready",           // 32
        "can_fit_iaijutsu",       // 33
        "combo_step",             // 34
    ];

    /// <summary>当前是否已注入有效的候选残差规则。</summary>
    public static bool IsActive => _ruleCount > 0;

    /// <summary>当前注入的残差规则中是否包含 oGCD 抑制规则。</summary>
    public static bool HasSuppressRules => _hasSuppressRules;

    /// <summary>将标准 <c>lane + actionKey</c> 映射为武士残差动作编码。</summary>
    public static int ResolveLaneAndActionCode(string lane, string actionKey)
    {
        var normLane = lane.Trim().ToLowerInvariant();
        var normKey = actionKey.Trim().ToLowerInvariant();

        if (normLane is "suppress-ogcd" or "suppress")
        {
            return normKey switch
            {
                "ikishoten" => -1,
                "potion" => -2,
                "shoha-urgent" => -3,
                "meikyo" or "meikyo-shisui" => -4,
                "senei" or "guren" or "senei-guren" => -5,
                "zanshin" => -6,
                "shoha" => -7,
                "true-north" => -8,
                "hagakure" => -9,
                "shinten" or "kyuten" or "shinten-kyuten" => -10,
                "gyoten" => -11,
                "yaten" => -12,
                "meditate" => -13,
                _ => throw new ArgumentException($"Unsupported SAM suppress-ogcd action key '{actionKey}'."),
            };
        }

        if (normLane == "ogcd")
        {
            return normKey switch
            {
                "ikishoten" => 101,
                "potion" => 102,
                "meikyo" or "meikyo-shisui" => 103,
                "senei" => 104,
                "guren" => 105,
                "zanshin" => 106,
                "shoha" => 107,
                "hagakure" => 108,
                "shinten" => 109,
                "kyuten" => 110,
                "gyoten" => 111,
                "yaten" => 112,
                "meditate" => 113,
                _ => throw new ArgumentException($"Unsupported SAM oGCD residual action key '{actionKey}'."),
            };
        }

        return normKey switch
        {
            "hakaze" or "gyofu" => 1,
            "jinpu" => 2,
            "shifu" => 3,
            "yukikaze" => 4,
            "gekko" => 5,
            "kasha" => 6,
            "enpi" => 7,
            "fuko" or "fuga" => 8,
            "mangetsu" => 9,
            "oka" => 10,
            "higanbana" => 11,
            "tenka-goken" => 12,
            "tendo-goken" => 13,
            "midare-setsugekka" => 14,
            "tendo-setsugekka" => 15,
            "kaeshi-goken" => 16,
            "tendo-kaeshi-goken" => 17,
            "kaeshi-setsugekka" => 18,
            "tendo-kaeshi-setsugekka" => 19,
            "ogi-namikiri" => 20,
            "kaeshi-namikiri" => 21,
            _ => throw new ArgumentException($"Unsupported SAM GCD residual action key '{actionKey}'."),
        };
    }

    /// <summary>通过纯基元数组设置候选残差规则（1..99 为 GCD，101..199 为 oGCD，-1..-13 为 oGCD 抑制位）。</summary>
    internal static void SetCandidateRules(
        int[] laneAndActionCodes,
        int[] rulePredicateCounts,
        int[] featureIndices,
        int[] ops,
        float[] thresholds)
    {
        _laneAndActionCodes = laneAndActionCodes;
        _rulePredCounts = rulePredicateCounts;
        _featIdx = featureIndices;
        _ops = ops;
        _thresholds = thresholds;
        var count = Math.Min(laneAndActionCodes.Length, rulePredicateCounts.Length);
        var hasSuppress = false;
        for (var i = 0; i < count; i++)
        {
            if (laneAndActionCodes[i] < 0)
            {
                hasSuppress = true;
                break;
            }
        }
        _hasSuppressRules = hasSuppress;
        _ruleCount = count;
    }

    /// <summary>清空当前注入的所有残差候选规则。</summary>
    internal static void Clear()
    {
        _ruleCount = 0;
        _hasSuppressRules = false;
        _laneAndActionCodes = [];
        _rulePredCounts = [];
        _featIdx = [];
        _ops = [];
        _thresholds = [];
    }

    /// <summary>求值注入的残差 GCD 规则表。</summary>
    public static ResolverResult EvaluateGcd(in SamuraiContext ctx)
    {
        var count = _ruleCount;
        if (count == 0)
            return ResolverResult.NoDecision;

        var predOffset = 0;
        for (var r = 0; r < count; r++)
        {
            var code = _laneAndActionCodes[r];
            var predCount = _rulePredCounts[r];
            if (code is > 0 and < 100 && MatchesGcdPredicates(in ctx, predOffset, predCount))
            {
                if (TryDispatchGcdByCode(in ctx, code, out var result))
                    return result;
            }
            predOffset += predCount;
        }

        return ResolverResult.NoDecision;
    }

    /// <summary>求值注入的残差 oGCD 分发规则表。</summary>
    public static ResolverResult EvaluateOgcd(in SamuraiContext ctx)
    {
        var count = _ruleCount;
        if (count == 0)
            return ResolverResult.NoDecision;

        var predOffset = 0;
        for (var r = 0; r < count; r++)
        {
            var code = _laneAndActionCodes[r];
            var predCount = _rulePredCounts[r];
            if (code >= 100 && MatchesOgcdPredicates(in ctx, predOffset, predCount))
            {
                if (TryDispatchOgcdByCode(in ctx, code, out var result))
                    return result;
            }
            predOffset += predCount;
        }

        return ResolverResult.NoDecision;
    }

    /// <summary>求值注入的残差 oGCD 抑制掩码（bits 0..12）。</summary>
    public static ulong GetSuppressedOgcdMask(in SamuraiContext ctx)
    {
        var count = _ruleCount;
        if (!_hasSuppressRules || count == 0)
            return 0UL;

        ulong mask = 0UL;
        var predOffset = 0;
        for (var r = 0; r < count; r++)
        {
            var code = _laneAndActionCodes[r];
            var predCount = _rulePredCounts[r];
            if (code is >= -13 and <= -1 && MatchesOgcdPredicates(in ctx, predOffset, predCount))
                mask |= 1UL << (-code - 1);
            predOffset += predCount;
        }

        return mask;
    }

    private static bool MatchesGcdPredicates(in SamuraiContext ctx, int offset, int predCount)
    {
        for (var i = 0; i < predCount; i++)
        {
            var idx = offset + i;
            var val = EvaluateGcdFeature(in ctx, _featIdx[idx]);
            var thr = _thresholds[idx];
            if (_ops[idx] == 0)
            {
                if (val > thr)
                    return false;
            }
            else
            {
                if (val <= thr)
                    return false;
            }
        }
        return true;
    }

    private static bool MatchesOgcdPredicates(in SamuraiContext ctx, int offset, int predCount)
    {
        for (var i = 0; i < predCount; i++)
        {
            var idx = offset + i;
            var val = EvaluateOgcdFeature(in ctx, _featIdx[idx]);
            var thr = _thresholds[idx];
            if (_ops[idx] == 0)
            {
                if (val > thr)
                    return false;
            }
            else
            {
                if (val <= thr)
                    return false;
            }
        }
        return true;
    }

    /// <summary>按索引读取与 <see cref="GcdFeatureNames"/> 1:1 对齐的武士 GCD 特征值（零堆分配）。</summary>
    internal static float EvaluateGcdFeature(in SamuraiContext ctx, int featureIndex)
    {
        var gcdMs = Math.Max(1L, ctx.GcdMs);
        var mini = ctx.BuildMiniState();
        return featureIndex switch
        {
            0 => ctx.Level,
            1 => ctx.CircleHits,
            2 => ctx.GokenHits,
            3 => ctx.WithinMelee ? 1f : 0f,
            4 => ctx.MeleeReach ? 1f : 0f,
            5 => ctx.Distance ?? 99f,
            6 => ctx.Kenki,
            7 => ctx.EffectiveKenki,
            8 => ctx.Meditation,
            9 => ctx.SenCount,
            10 => (int)ctx.Sen,
            11 => (int)ctx.Kaeshi,
            12 => ctx.HasMeikyo ? 1f : 0f,
            13 => ctx.HasTendo ? 1f : 0f,
            14 => ctx.HasFugetsu ? 1f : 0f,
            15 => ctx.HasFuka ? 1f : 0f,
            16 => Remaining(ctx.Frame, FugetsuStatus) / (float)gcdMs,
            17 => Remaining(ctx.Frame, FukaStatus) / (float)gcdMs,
            18 => mini.OgiRemainingMs / (float)gcdMs,
            19 => mini.TargetHiganbanaRemainingMs / (float)gcdMs,
            20 => mini.HasEnhancedEnpi ? 1f : 0f,
            21 => mini.ComboStep,
            22 => ctx.InOwnBurst ? 1f : 0f,
            23 => mini.RaidBurstRemainingMs / (float)gcdMs,
            24 => ctx.BurstClock.ExpectedInMs is { } exp ? exp / (float)gcdMs : 999f,
            25 => ctx.ExpectedSoon ? 1f : 0f,
            26 => ClampGcds(ctx.FightRemainingMs, gcdMs),
            27 => ClampGcds(ctx.DowntimeInMs, gcdMs),
            28 => ctx.DumpBeforeFightEnd ? 1f : 0f,
            29 => ctx.DowntimeSoon ? 1f : 0f,
            30 => ctx.Moving ? 1f : 0f,
            31 => ctx.NeedsHiganbana ? 1f : 0f,
            32 => mini.MeikyoCharges,
            33 => Math.Min(60f, mini.IkishotenCdMs / (float)gcdMs),
            _ => 0f,
        };
    }

    /// <summary>按索引读取与 <see cref="OgcdFeatureNames"/> 1:1 对齐的武士 oGCD 特征值（零堆分配）。</summary>
    internal static float EvaluateOgcdFeature(in SamuraiContext ctx, int featureIndex)
    {
        var gcdMs = Math.Max(1L, ctx.GcdMs);
        var mini = ctx.BuildMiniState();
        return featureIndex switch
        {
            0 => ctx.Level,
            1 => ctx.WithinMelee ? 1f : 0f,
            2 => ctx.MeleeReach ? 1f : 0f,
            3 => ctx.Distance ?? 99f,
            4 => ctx.CircleHits,
            5 => ctx.GokenHits,
            6 => ctx.Kenki,
            7 => ctx.EffectiveKenki,
            8 => mini.NextGcdKenkiGain,
            9 => SamuraiMicroRollout.WillKenkiOvercap(in mini, ctx.Level, ctx.ExpectedSoon, 85) ? 1f : 0f,
            10 => ctx.Meditation,
            11 => ctx.SenCount,
            12 => ctx.HasMeikyo ? 1f : 0f,
            13 => ctx.HasTendo ? 1f : 0f,
            14 => ctx.HasFugetsu ? 1f : 0f,
            15 => ctx.HasFuka ? 1f : 0f,
            16 => ctx.HasZanshinReady ? 1f : 0f,
            17 => mini.ZanshinRemainingMs / (float)gcdMs,
            18 => mini.HasOgiReady ? 1f : 0f,
            19 => mini.MeikyoCharges,
            20 => SamuraiMicroRollout.ComputeMeikyoTimeToCapMs(in mini) / (float)gcdMs,
            21 => Math.Min(60f, mini.IkishotenCdMs / (float)gcdMs),
            22 => Math.Min(60f, mini.SeneiCdMs / (float)gcdMs),
            23 => ctx.InOwnBurst ? 1f : 0f,
            24 => mini.RaidBurstRemainingMs / (float)gcdMs,
            25 => ctx.BurstClock.ExpectedInMs is { } exp ? exp / (float)gcdMs : 999f,
            26 => ctx.ExpectedSoon ? 1f : 0f,
            27 => mini.HasPartyBuffer ? 1f : 0f,
            28 => mini.GcdRemainingMs / (float)gcdMs,
            29 => ClampGcds(ctx.FightRemainingMs, gcdMs),
            30 => ClampGcds(ctx.DowntimeInMs, gcdMs),
            31 => ctx.Moving ? 1f : 0f,
            32 => IsSamuraiPotionReady(in ctx) ? 1f : 0f,
            33 => SamuraiMicroRollout.CanFitCastIaijutsu(in mini, ctx.Level) ? 1f : 0f,
            34 => mini.ComboStep,
            _ => 0f,
        };
    }

    /// <summary>按动作编码零分配分发武士 GCD 技能。</summary>
    internal static bool TryDispatchGcdByCode(in SamuraiContext ctx, int actionCode, out ResolverResult result)
    {
        result = ResolverResult.NoDecision;
        switch (actionCode)
        {
            case 1:
                if (ReadyOnTarget(ctx.Frame, Hakaze, ctx.Target, ctx.WithinMelee, ctx.Forecast))
                {
                    result = WeaponSkill(Hakaze, ctx.Hostile);
                    return true;
                }
                return false;
            case 2:
                if (ctx.Level >= JinpuLevel
                    && (ctx.HasMeikyo || IsStarterCombo(ctx.Frame))
                    && ReadyOnTarget(ctx.Frame, Jinpu, ctx.Target, ctx.WithinMelee, ctx.Forecast))
                {
                    result = WeaponSkill(Jinpu, ctx.Hostile);
                    return true;
                }
                return false;
            case 3:
                if (ctx.Level >= ShifuLevel
                    && (ctx.HasMeikyo || IsStarterCombo(ctx.Frame))
                    && ReadyOnTarget(ctx.Frame, Shifu, ctx.Target, ctx.WithinMelee, ctx.Forecast))
                {
                    result = WeaponSkill(Shifu, ctx.Hostile);
                    return true;
                }
                return false;
            case 4:
                if (ctx.Level >= YukikazeLevel
                    && (ctx.HasMeikyo || IsStarterCombo(ctx.Frame))
                    && ReadyOnTarget(ctx.Frame, Yukikaze, ctx.Target, ctx.WithinMelee, ctx.Forecast))
                {
                    result = WeaponSkill(Yukikaze, ctx.Hostile);
                    return true;
                }
                return false;
            case 5:
                if (ctx.Level >= GekkoLevel
                    && (ctx.HasMeikyo || LastComboId(ctx.Frame) == Jinpu.CanonicalId)
                    && ReadyOnTarget(ctx.Frame, Gekko, ctx.Target, ctx.WithinMelee, ctx.Forecast))
                {
                    result = WeaponSkill(Gekko, ctx.Hostile);
                    return true;
                }
                return false;
            case 6:
                if (ctx.Level >= KashaLevel
                    && (ctx.HasMeikyo || LastComboId(ctx.Frame) == Shifu.CanonicalId)
                    && ReadyOnTarget(ctx.Frame, Kasha, ctx.Target, ctx.WithinMelee, ctx.Forecast))
                {
                    result = WeaponSkill(Kasha, ctx.Hostile);
                    return true;
                }
                return false;
            case 7:
                if (ctx.Level >= EnpiLevel
                    && (HasStatus(ctx.Frame, EnhancedEnpiStatus) || ctx.AllowUnenhancedEnpi)
                    && ReadyOnTarget(ctx.Frame, Enpi, ctx.Target, ctx.Distance is <= EnpiRange, ctx.Forecast))
                {
                    result = IntentBuild.Gcd(Enpi.Key, ctx.Hostile);
                    return true;
                }
                return false;
            case 8:
                if (!ctx.Frame.AoeDisabled && ctx.Level >= FugaLevel)
                {
                    if (ctx.Level >= FukoLevel && ctx.CircleHits > 0 && Ready(ctx.Frame, Fuko, ctx.Forecast))
                    {
                        result = SelfGcd(Fuko);
                        return true;
                    }
                    if (ctx.Level < FukoLevel && ReadyOnTarget(ctx.Frame, Fuga, ctx.Target, ctx.Distance is <= ConeRadius, ctx.Forecast))
                    {
                        result = IntentBuild.Gcd(Fuga.Key, ctx.Hostile);
                        return true;
                    }
                }
                return false;
            case 9:
                if (!ctx.Frame.AoeDisabled && ctx.Level >= MangetsuLevel && ctx.CircleHits > 0
                    && (ctx.HasMeikyo || IsAoeStarterCombo(ctx.Frame))
                    && Ready(ctx.Frame, Mangetsu, ctx.Forecast))
                {
                    result = SelfGcd(Mangetsu);
                    return true;
                }
                return false;
            case 10:
                if (!ctx.Frame.AoeDisabled && ctx.Level >= OkaLevel && ctx.CircleHits > 0
                    && (ctx.HasMeikyo || IsAoeStarterCombo(ctx.Frame))
                    && Ready(ctx.Frame, Oka, ctx.Forecast))
                {
                    result = SelfGcd(Oka);
                    return true;
                }
                return false;
            case 11:
                if (!ctx.Moving && ctx.SenCount == 1 && ctx.NeedsHiganbana
                    && ReadyOnTarget(ctx.Frame, Higanbana, ctx.Target, ctx.Distance is <= IaijutsuRange, ctx.Forecast))
                {
                    result = IntentBuild.Gcd(Higanbana.Key, ctx.Hostile);
                    return true;
                }
                return false;
            case 12:
                if (!ctx.Moving && !ctx.Frame.AoeDisabled && ctx.SenCount == 2 && ctx.GokenHits > 0
                    && Ready(ctx.Frame, TenkaGoken, ctx.Forecast))
                {
                    result = SelfGcd(TenkaGoken);
                    return true;
                }
                return false;
            case 13:
                if (!ctx.Moving && !ctx.Frame.AoeDisabled && ctx.HasTendo && ctx.SenCount == 2 && ctx.GokenHits > 0
                    && Ready(ctx.Frame, TendoGoken, ctx.Forecast))
                {
                    result = SelfGcd(TendoGoken);
                    return true;
                }
                return false;
            case 14:
                if (!ctx.Moving && ctx.SenCount == 3
                    && ReadyOnTarget(ctx.Frame, MidareSetsugekka, ctx.Target, ctx.Distance is <= IaijutsuRange, ctx.Forecast))
                {
                    result = IntentBuild.Gcd(MidareSetsugekka.Key, ctx.Hostile);
                    return true;
                }
                return false;
            case 15:
                if (!ctx.Moving && ctx.HasTendo && ctx.SenCount == 3
                    && ReadyOnTarget(ctx.Frame, TendoSetsugekka, ctx.Target, ctx.Distance is <= IaijutsuRange, ctx.Forecast))
                {
                    result = IntentBuild.Gcd(TendoSetsugekka.Key, ctx.Hostile);
                    return true;
                }
                return false;
            case 16:
                if (!ctx.Frame.AoeDisabled && ctx.GokenHits > 0 && IsKaeshiGokenReady(in ctx)
                    && Ready(ctx.Frame, KaeshiGoken, ctx.Forecast))
                {
                    result = SelfGcd(KaeshiGoken);
                    return true;
                }
                return false;
            case 17:
                if (!ctx.Frame.AoeDisabled && ctx.GokenHits > 0 && IsKaeshiGokenReady(in ctx)
                    && Ready(ctx.Frame, TendoKaeshiGoken, ctx.Forecast))
                {
                    result = SelfGcd(TendoKaeshiGoken);
                    return true;
                }
                return false;
            case 18:
                if (IsKaeshiSetsugekkaReady(in ctx)
                    && ReadyOnTarget(ctx.Frame, KaeshiSetsugekka, ctx.Target, ctx.Distance is <= IaijutsuRange, ctx.Forecast))
                {
                    result = IntentBuild.Gcd(KaeshiSetsugekka.Key, ctx.Hostile);
                    return true;
                }
                return false;
            case 19:
                if (IsKaeshiSetsugekkaReady(in ctx)
                    && ReadyOnTarget(ctx.Frame, TendoKaeshiSetsugekka, ctx.Target, ctx.Distance is <= IaijutsuRange, ctx.Forecast))
                {
                    result = IntentBuild.Gcd(TendoKaeshiSetsugekka.Key, ctx.Hostile);
                    return true;
                }
                return false;
            case 20:
                if (!ctx.Moving && HasStatus(ctx.Frame, OgiNamikiriReadyStatus)
                    && ReadyOnTarget(ctx.Frame, OgiNamikiri, ctx.Target, ctx.Distance is <= ConeRadius, ctx.Forecast))
                {
                    result = IntentBuild.Gcd(OgiNamikiri.Key, ctx.Hostile);
                    return true;
                }
                return false;
            case 21:
                if (ctx.Kaeshi == SamuraiKaeshi.Namikiri
                    && ReadyOnTarget(ctx.Frame, KaeshiNamikiri, ctx.Target, ctx.Distance is <= ConeRadius, ctx.Forecast))
                {
                    result = IntentBuild.Gcd(KaeshiNamikiri.Key, ctx.Hostile);
                    return true;
                }
                return false;
            default:
                return false;
        }
    }

    /// <summary>按动作编码零分配分发武士 oGCD 技能。</summary>
    internal static bool TryDispatchOgcdByCode(in SamuraiContext ctx, int actionCode, out ResolverResult result)
    {
        result = ResolverResult.NoDecision;
        switch (actionCode)
        {
            case 101:
                if (!ctx.Frame.BurstDisabled && !ctx.PackDying && ctx.HasUptime
                    && ctx.EffectiveKenki <= KenkiCap - IkishotenKenkiGain
                    && !PendingEffectQuery.IsActionOnDebounce(ctx.Frame, Ikishoten.Key, KenkiGuardMs)
                    && Ready(ctx.Frame, Ikishoten))
                {
                    result = SelfOgcd(Ikishoten);
                    return true;
                }
                return false;
            case 102:
                if (IsSamuraiPotionReady(in ctx))
                {
                    result = IntentBuild.Potion(Potion.Key);
                    return true;
                }
                return false;
            case 103:
                if (!ctx.Frame.BurstDisabled && !ctx.PackDying && ctx.HasUptime
                    && !ctx.HasMeikyo && !ctx.IsMeikyoPending
                    && !PendingEffectQuery.IsActionOnDebounce(ctx.Frame, MeikyoShisui.Key, MeikyoGraceMs)
                    && Ready(ctx.Frame, MeikyoShisui))
                {
                    result = SelfOgcd(MeikyoShisui);
                    return true;
                }
                return false;
            case 104:
                if (!ctx.Frame.BurstDisabled && !ctx.PackDying
                    && ctx.EffectiveKenki >= SeneiGurenCost
                    && !PendingEffectQuery.IsActionOnDebounce(ctx.Frame, Senei.Key, KenkiGuardMs)
                    && ReadyOnTarget(ctx.Frame, Senei, ctx.Target, ctx.WithinMelee))
                {
                    result = IntentBuild.Ogcd(Senei.Key, target: ctx.Hostile);
                    return true;
                }
                return false;
            case 105:
                if (!ctx.Frame.BurstDisabled && !ctx.PackDying
                    && ctx.EffectiveKenki >= SeneiGurenCost
                    && !PendingEffectQuery.IsActionOnDebounce(ctx.Frame, Guren.Key, KenkiGuardMs)
                    && ReadyOnTarget(ctx.Frame, Guren, ctx.Target, ctx.Distance is <= LineLength))
                {
                    result = IntentBuild.Ogcd(Guren.Key, target: ctx.Hostile);
                    return true;
                }
                return false;
            case 106:
                if (ctx.HasZanshinReady && ctx.EffectiveKenki >= ZanshinCost
                    && !PendingEffectQuery.IsActionOnDebounce(ctx.Frame, Zanshin.Key, KenkiGuardMs)
                    && ReadyOnTarget(ctx.Frame, Zanshin, ctx.Target, ctx.Distance is <= ConeRadius))
                {
                    result = IntentBuild.Ogcd(Zanshin.Key, target: ctx.Hostile);
                    return true;
                }
                return false;
            case 107:
                if (ctx.Meditation >= MeditationCap
                    && ReadyOnTarget(ctx.Frame, Shoha, ctx.Target, ctx.Distance is <= LineLength))
                {
                    result = IntentBuild.Ogcd(Shoha.Key, target: ctx.Hostile);
                    return true;
                }
                return false;
            case 108:
                if (ctx.SenCount > 0 && !ctx.IsPostCastPending && Ready(ctx.Frame, Hagakure))
                {
                    result = SelfOgcd(Hagakure);
                    return true;
                }
                return false;
            case 109:
                if (ctx.EffectiveKenki >= ShintenCost
                    && ReadyOnTarget(ctx.Frame, Shinten, ctx.Target, ctx.WithinMelee))
                {
                    result = IntentBuild.Ogcd(Shinten.Key, target: ctx.Hostile);
                    return true;
                }
                return false;
            case 110:
                if (!ctx.Frame.AoeDisabled && ctx.EffectiveKenki >= KyutenCost && ctx.CircleHits > 0
                    && Ready(ctx.Frame, Kyuten))
                {
                    result = SelfOgcd(Kyuten);
                    return true;
                }
                return false;
            case 111:
                if (ctx.EffectiveKenki >= GyotenCost + SamuraiOgcdRules.ComputeKenkiReserve(in ctx)
                    && ctx.AutoDamageDashEnabled
                    && !ctx.Frame.IsProactiveAttack
                    && ctx.Frame.WorldHints.IsDashSafe != false
                    && ctx.Frame.WorldHints.ImminentSpecialMode != WorldSpecialMode.NoMovement
                    && DamageDashRangeGuard.Allows(ctx.Frame, ctx.Distance)
                    && !(ctx.Frame.Player.IsMoving == true && SettingQuery.ReadBoolOrDefault(ctx.CallbackContext, SamuraiSettings.HoldGyotenWhileMoving, true))
                    && (ctx.MeleeReach || ctx.Target is not { IsCasting: true })
                    && (ctx.DumpBeforeFightEnd || ctx.DowntimeSoon
                        || ctx.Frame.ExecutionWindow.RemainingWeaveCapacity >= 2
                        || ctx.Frame.ExecutionWindow.GcdRemainingMs is null or 0 or >= 850)
                    && ReadyOnTarget(ctx.Frame, Gyoten, ctx.Target, ctx.Distance is <= GyotenRange))
                {
                    result = IntentBuild.Ogcd(Gyoten.Key, target: ctx.Hostile);
                    return true;
                }
                return false;
            case 112:
                if (ctx.EffectiveKenki >= YatenCost
                    && !ctx.Frame.IsProactiveAttack
                    && ctx.Frame.WorldHints.IsBackdashSafe != false
                    && ctx.Frame.WorldHints.ImminentSpecialMode != WorldSpecialMode.NoMovement
                    && ReadyOnTarget(ctx.Frame, Yaten, ctx.Target, ctx.Distance is <= YatenRange))
                {
                    result = IntentBuild.Ogcd(Yaten.Key, target: ctx.Hostile);
                    return true;
                }
                return false;
            case 113:
                if (ctx.Level >= MeditateLevel && !ctx.HasTargetOrUptime && !ctx.Moving
                    && !HasStatus(ctx.Frame, MeditateStatus) && Ready(ctx.Frame, Meditate))
                {
                    result = ResolverResult.Execute(IntentBuild.Ogcd(Meditate.Key, target: ActionTarget.Self).Intent with { OgcdWeavePolicy = OgcdWeavePolicy.AllowIdle });
                    return true;
                }
                return false;
            default:
                return false;
        }
    }

    private static bool IsSamuraiPotionReady(in SamuraiContext ctx)
    {
        var burst = ctx.BurstClock;
        return ctx.Frame.AutoPotionEnabled
            && ctx.MeleeReach
            && ctx.HasFugetsu
            && (ctx.InOwnBurst || burst.RemainingMs > 250)
            && burst.IsWithinBurstWindow(postStartMs: 22_000)
            && BurstPotionGuard.CanUse(ctx.Frame, Potion.Key, ctx.Target, ctx.FightRemainingMs, ctx.DowntimeInMs);
    }

    private static bool IsKaeshiSetsugekkaReady(in SamuraiContext ctx) =>
        ctx.HasKaeshiSetsugekkaReady;

    private static bool IsKaeshiGokenReady(in SamuraiContext ctx) =>
        ctx.HasKaeshiGokenReady;

    private static uint LastComboId(ICombatFrame frame) =>
        frame.Player.Combo is { RemainingMs: > 0 } active ? active.LastActionId : 0;

    private static bool IsStarterCombo(ICombatFrame frame)
    {
        var last = LastComboId(frame);
        return last == Hakaze.CanonicalId || last == GyofuId;
    }

    private static bool IsAoeStarterCombo(ICombatFrame frame)
    {
        var last = LastComboId(frame);
        return last == Fuga.CanonicalId || last == Fuko.CanonicalId;
    }

    private static float ClampGcds(long ms, long gcdMs) =>
        ms == long.MaxValue ? 120f : Math.Min(120f, Math.Max(0L, ms) / (float)gcdMs);
}
