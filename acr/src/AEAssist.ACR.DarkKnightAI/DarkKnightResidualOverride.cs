using System.Diagnostics.CodeAnalysis;
using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.DarkKnight;
using static AEAssist.ACR.DarkKnightAI.DarkKnightPolicy;
using static AEAssist4.Jobs.DarkKnight.DarkKnightActions;
using static AEAssist4.Jobs.DarkKnight.DarkKnightJobFacts;

namespace AEAssist.ACR.DarkKnightAI;

/// <summary>
/// 暗黑骑士残差候选规则热加载与零分配求值器：
/// 供离线 <c>eval-worker</c> / <c>optimize-acr</c> 通过纯基元数组注入候选残差规则，并在未激活时零开销直通。
/// </summary>
[SuppressMessage("AEAssist4", "AEAS0011", Justification = "Offline eval-worker candidate rule override seam; initialized once before combat enable on the framework thread.")]
internal static class DarkKnightResidualOverride
{
    private static int _ruleCount;
    private static bool _hasSuppressRules;
    private static int[] _laneAndActionCodes = [];
    private static int[] _rulePredCounts = [];
    private static int[] _featIdx = [];
    private static int[] _ops = [];
    private static float[] _thresholds = [];

    /// <summary>暗黑骑士 GCD 残差特征名表（与 <see cref="EvaluateGcdFeature"/> 索引 0..29 一一对应）。</summary>
    public static readonly string[] GcdFeatureNames =
    [
        "level",                    // 0
        "hits",                     // 1
        "within_melee",             // 2
        "within_line",              // 3
        "within_ranged",            // 4
        "distance_yalms",           // 5
        "blood",                    // 6
        "mp",                       // 7
        "darkside_rem_gcds",        // 8
        "shadow_rem_gcds",          // 9
        "delirium_stacks",          // 10
        "delirium_rem_gcds",        // 11
        "delirium_step",            // 12
        "bw_stacks",                // 13
        "scorn_rem_gcds",           // 14
        "disesteem_ready",          // 15
        "combo_step",               // 16
        "combo_blood_overflow",     // 17
        "bw_overflow",              // 18
        "in_own_burst",             // 19
        "raid_rem_gcds",            // 20
        "raid_expected_in_gcds",    // 21
        "expected_soon",            // 22
        "fight_rem_gcds",           // 23
        "downtime_in_gcds",         // 24
        "dump_before_end",          // 25
        "end_window_dump",          // 26
        "downtime_soon",            // 27
        "is_moving",                // 28
        "out_of_melee_long",        // 29
    ];

    /// <summary>暗黑骑士 oGCD 残差特征名表（与 <see cref="EvaluateOgcdFeature"/> 索引 0..34 一一对应）。</summary>
    public static readonly string[] OgcdFeatureNames =
    [
        "level",                    // 0
        "hits",                     // 1
        "within_melee",             // 2
        "within_line",              // 3
        "within_ranged",            // 4
        "distance_yalms",           // 5
        "blood",                    // 6
        "mp",                       // 7
        "has_dark_arts",            // 8
        "darkside_rem_gcds",        // 9
        "shadow_rem_gcds",          // 10
        "delirium_stacks",          // 11
        "bw_stacks",                // 12
        "sb_charges",               // 13
        "sb_next_charge_gcds",      // 14
        "bw_cd_gcds",               // 15
        "carve_cd_gcds",            // 16
        "salted_earth_active",      // 17
        "salted_earth_rem_gcds",    // 18
        "in_own_burst",             // 19
        "raid_rem_gcds",            // 20
        "raid_expected_in_gcds",    // 21
        "expected_soon",            // 22
        "has_party_buffer",         // 23
        "gcd_rem_gcds",             // 24
        "fight_rem_gcds",           // 25
        "downtime_in_gcds",         // 26
        "dump_before_end",          // 27
        "downtime_soon",            // 28
        "is_moving",                // 29
        "out_of_melee_long",        // 30
        "will_mp_overcap",          // 31
        "hold_flood_for_edge",      // 32
        "potion_ready",             // 33
        "combo_step",               // 34
    ];

    /// <summary>当前是否已注入有效的候选残差规则。</summary>
    public static bool IsActive => _ruleCount > 0;

    /// <summary>当前注入的残差规则中是否包含 oGCD 抑制规则。</summary>
    public static bool HasSuppressRules => _hasSuppressRules;

    /// <summary>将标准 <c>lane + actionKey</c> 映射为暗黑骑士残差动作编码。</summary>
    public static int ResolveLaneAndActionCode(string lane, string actionKey)
    {
        var normLane = lane.Trim().ToLowerInvariant();
        var normKey = actionKey.Trim().ToLowerInvariant();

        if (normLane is "suppress-ogcd" or "suppress")
        {
            return normKey switch
            {
                "living-shadow" => -1,
                "potion" => -2,
                "blood-weapon" or "delirium" => -3,
                "salted-earth" => -4,
                "salt-and-darkness" => -5,
                "carve-and-spit" or "abyssal-drain" or "carve-abyssal" => -6,
                "shadowbringer" => -7,
                "shadowbringer-cap" => -8,
                "darkside-mp-cap" => -9,
                "darkside-burst" => -10,
                _ => throw new ArgumentException($"Unsupported DRK suppress-ogcd action key '{actionKey}'."),
            };
        }

        if (normLane == "ogcd")
        {
            return normKey switch
            {
                "living-shadow" => 101,
                "potion" => 102,
                "blood-weapon" or "delirium" => 103,
                "salted-earth" => 104,
                "salt-and-darkness" => 105,
                "carve-and-spit" => 106,
                "abyssal-drain" => 107,
                "shadowbringer" => 108,
                "edge-of-darkness" or "edge-of-shadow" => 109,
                "flood-of-darkness" or "flood-of-shadow" => 110,
                _ => throw new ArgumentException($"Unsupported DRK oGCD residual action key '{actionKey}'."),
            };
        }

        return normKey switch
        {
            "hard-slash" => 1,
            "syphon-strike" => 2,
            "souleater" => 3,
            "unmend" => 4,
            "unleash" => 5,
            "stalwart-soul" => 6,
            "bloodspiller" => 7,
            "quietus" => 8,
            "scarlet-delirium" => 9,
            "comeuppance" => 10,
            "torcleaver" => 11,
            "impalement" => 12,
            "disesteem" => 13,
            _ => throw new ArgumentException($"Unsupported DRK GCD residual action key '{actionKey}'."),
        };
    }

    /// <summary>通过纯基元数组设置候选残差规则（1..99 为 GCD，101..199 为 oGCD，-1..-10 为 oGCD 抑制位）。</summary>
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
    internal static void ClearCandidateRules()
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
    public static ResolverResult EvaluateGcd(in DarkKnightGcdContext ctx)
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
    public static ResolverResult EvaluateOgcd(in DarkKnightOgcdContext ctx)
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

    /// <summary>求值注入的残差 oGCD 抑制掩码（bits 0..9）。</summary>
    public static ulong GetSuppressedOgcdMask(in DarkKnightOgcdContext ctx)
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
            if (code is >= -10 and <= -1 && MatchesOgcdPredicates(in ctx, predOffset, predCount))
                mask |= 1UL << (-code - 1);
            predOffset += predCount;
        }

        return mask;
    }

    private static bool MatchesGcdPredicates(in DarkKnightGcdContext ctx, int offset, int predCount)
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

    private static bool MatchesOgcdPredicates(in DarkKnightOgcdContext ctx, int offset, int predCount)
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

    /// <summary>按索引读取与 <see cref="GcdFeatureNames"/> 1:1 对齐的暗黑骑士 GCD 特征值（零堆分配）。</summary>
    internal static float EvaluateGcdFeature(in DarkKnightGcdContext ctx, int featureIndex)
    {
        var gcdMs = Math.Max(1L, ctx.GcdMs);
        var mini = ctx.BuildMiniState();
        return featureIndex switch
        {
            0 => ctx.Level,
            1 => ctx.Hits,
            2 => ctx.WithinMeleeRange ? 1f : 0f,
            3 => mini.WithinLineLength ? 1f : 0f,
            4 => ctx.WithinRangedReach ? 1f : 0f,
            5 => ctx.Distance ?? 99f,
            6 => ctx.Blood,
            7 => mini.Mp,
            8 => mini.DarksideRemainingMs / (float)gcdMs,
            9 => mini.ShadowRemainingMs / (float)gcdMs,
            10 => mini.DeliriumStacks,
            11 => (ctx.DeliriumNewRemainingMs ?? 0L) / (float)gcdMs,
            12 => (int)(ctx.Gauge?.DeliriumStep ?? DarkKnightDeliriumStep.ScarletDelirium),
            13 => mini.BloodWeaponStacks,
            14 => mini.ScornRemainingMs / (float)gcdMs,
            15 => ctx.DisesteemReady ? 1f : 0f,
            16 => mini.ComboStep,
            17 => ctx.ComboBloodOverflow ? 1f : 0f,
            18 => ctx.BloodWeaponOverflow ? 1f : 0f,
            19 => ctx.InOwnBurst ? 1f : 0f,
            20 => mini.RaidBurstRemainingMs / (float)gcdMs,
            21 => ctx.BurstClock.ExpectedInMs is { } exp ? exp / (float)gcdMs : 999f,
            22 => ctx.ExpectedSoon ? 1f : 0f,
            23 => ClampGcds(ctx.FightRemainingMs, gcdMs),
            24 => ClampGcds(ctx.DowntimeInMs, gcdMs),
            25 => ctx.DumpBeforeFightEnd ? 1f : 0f,
            26 => DarkKnightMicroRollout.IsEndOrDowntimeDumpWindow(in mini) ? 1f : 0f,
            27 => ctx.DowntimeSoon ? 1f : 0f,
            28 => mini.Moving ? 1f : 0f,
            29 => mini.OutOfMeleeLong ? 1f : 0f,
            _ => 0f,
        };
    }

    /// <summary>按索引读取与 <see cref="OgcdFeatureNames"/> 1:1 对齐的暗黑骑士 oGCD 特征值（零堆分配）。</summary>
    internal static float EvaluateOgcdFeature(in DarkKnightOgcdContext ctx, int featureIndex)
    {
        var gcdMs = Math.Max(1L, ctx.GcdMs);
        var mini = ctx.BuildMiniState();
        return featureIndex switch
        {
            0 => ctx.Level,
            1 => ctx.Hits,
            2 => ctx.WithinMeleeRange ? 1f : 0f,
            3 => ctx.WithinLineLength ? 1f : 0f,
            4 => ctx.WithinRangedReach ? 1f : 0f,
            5 => ctx.Distance ?? 99f,
            6 => ctx.Blood,
            7 => ctx.Mp,
            8 => ctx.HasDarkArts ? 1f : 0f,
            9 => mini.DarksideRemainingMs / (float)gcdMs,
            10 => mini.ShadowRemainingMs / (float)gcdMs,
            11 => mini.DeliriumStacks,
            12 => mini.BloodWeaponStacks,
            13 => mini.ShadowbringerCharges,
            14 => mini.ShadowbringerNextChargeMs / (float)gcdMs,
            15 => Math.Min(60f, mini.BloodWeaponCdMs / (float)gcdMs),
            16 => Math.Min(60f, mini.CarveCdMs / (float)gcdMs),
            17 => HasStatus(ctx.Frame, SaltedEarthStatus) ? 1f : 0f,
            18 => Remaining(ctx.Frame, SaltedEarthStatus) / (float)gcdMs,
            19 => ctx.InOwnBurst ? 1f : 0f,
            20 => mini.RaidBurstRemainingMs / (float)gcdMs,
            21 => ctx.BurstClock.ExpectedInMs is { } exp ? exp / (float)gcdMs : 999f,
            22 => ctx.ExpectedSoon ? 1f : 0f,
            23 => mini.HasPartyBuffer ? 1f : 0f,
            24 => mini.GcdRemainingMs / (float)gcdMs,
            25 => ClampGcds(ctx.FightRemainingMs, gcdMs),
            26 => ClampGcds(ctx.DowntimeInMs, gcdMs),
            27 => ctx.DumpBeforeFightEnd ? 1f : 0f,
            28 => ctx.DowntimeSoon ? 1f : 0f,
            29 => mini.Moving ? 1f : 0f,
            30 => mini.OutOfMeleeLong ? 1f : 0f,
            31 => DarkKnightMicroRollout.WillMpOvercap(in mini) ? 1f : 0f,
            32 => DarkKnightMicroRollout.ShouldHoldFloodForEdge(in mini) ? 1f : 0f,
            33 => DarkKnightOgcdRules.IsPotionReady(in ctx) ? 1f : 0f,
            34 => mini.ComboStep,
            _ => 0f,
        };
    }

    /// <summary>按动作编码零分配分发暗黑骑士 GCD 技能。</summary>
    internal static bool TryDispatchGcdByCode(in DarkKnightGcdContext ctx, int actionCode, out ResolverResult result)
    {
        result = ResolverResult.NoDecision;
        if (ctx.DeliriumPending)
            return false;

        switch (actionCode)
        {
            case 1:
                if (ReadyOnTarget(ctx.Frame, HardSlash, ctx.Target, ctx.WithinMeleeRange))
                {
                    result = WeaponSkill(HardSlash, ctx.Hostile);
                    return true;
                }
                return false;
            case 2:
                if (ctx.Level >= SyphonStrikeLevel
                    && LastComboId(ctx.Frame) == HardSlash.CanonicalId
                    && ReadyOnTarget(ctx.Frame, SyphonStrike, ctx.Target, ctx.WithinMeleeRange))
                {
                    result = WeaponSkill(SyphonStrike, ctx.Hostile);
                    return true;
                }
                return false;
            case 3:
                if (ctx.Level >= SouleaterLevel
                    && LastComboId(ctx.Frame) == SyphonStrike.CanonicalId
                    && ReadyOnTarget(ctx.Frame, Souleater, ctx.Target, ctx.WithinMeleeRange))
                {
                    result = WeaponSkill(Souleater, ctx.Hostile);
                    return true;
                }
                return false;
            case 4:
                if (ctx.Level >= UnmendLevel
                    && ReadyOnTarget(ctx.Frame, Unmend, ctx.Target, ctx.WithinRangedReach))
                {
                    result = IntentBuild.Gcd(Unmend.Key, ctx.Hostile);
                    return true;
                }
                return false;
            case 5:
                if (!ctx.Frame.AoeDisabled && ctx.Level >= UnleashLevel && ctx.Hits > 0
                    && Ready(ctx.Frame, Unleash))
                {
                    result = WeaponSkill(Unleash, ctx.Hostile);
                    return true;
                }
                return false;
            case 6:
                if (!ctx.Frame.AoeDisabled && ctx.Level >= StalwartSoulLevel && ctx.Hits > 0
                    && LastComboId(ctx.Frame) == Unleash.CanonicalId
                    && Ready(ctx.Frame, StalwartSoul))
                {
                    result = WeaponSkill(StalwartSoul, ctx.Hostile);
                    return true;
                }
                return false;
            case 7:
                if (ctx.Level >= BloodspillerLevel
                    && (ctx.DeliriumOldStacks > 0 || (ctx.Blood >= BloodCost && ctx.DeliriumNewStacks == 0))
                    && ReadyOnTarget(ctx.Frame, Bloodspiller, ctx.Target, ctx.WithinMeleeRange))
                {
                    result = WeaponSkill(Bloodspiller, ctx.Hostile);
                    return true;
                }
                return false;
            case 8:
                if (!ctx.Frame.AoeDisabled && ctx.Level >= QuietusLevel && ctx.Hits > 0
                    && (ctx.DeliriumOldStacks > 0 || (ctx.Blood >= BloodCost && ctx.DeliriumNewStacks == 0))
                    && Ready(ctx.Frame, Quietus))
                {
                    result = WeaponSkill(Quietus, ctx.Hostile);
                    return true;
                }
                return false;
            case 9:
                if (ctx.Level >= DeliriumComboLevel && ctx.DeliriumNewStacks > 0
                    && (ctx.Gauge?.DeliriumStep ?? DarkKnightDeliriumStep.ScarletDelirium) == DarkKnightDeliriumStep.ScarletDelirium
                    && ReadyOnTarget(ctx.Frame, ScarletDelirium, ctx.Target, ctx.WithinMeleeRange))
                {
                    result = WeaponSkill(ScarletDelirium, ctx.Hostile);
                    return true;
                }
                return false;
            case 10:
                if (ctx.Level >= DeliriumComboLevel && ctx.DeliriumNewStacks > 0
                    && ctx.Gauge?.DeliriumStep == DarkKnightDeliriumStep.Comeuppance
                    && ReadyOnTarget(ctx.Frame, Comeuppance, ctx.Target, ctx.WithinMeleeRange))
                {
                    result = WeaponSkill(Comeuppance, ctx.Hostile);
                    return true;
                }
                return false;
            case 11:
                if (ctx.Level >= DeliriumComboLevel && ctx.DeliriumNewStacks > 0
                    && ctx.Gauge?.DeliriumStep == DarkKnightDeliriumStep.Torcleaver
                    && ReadyOnTarget(ctx.Frame, Torcleaver, ctx.Target, ctx.WithinMeleeRange))
                {
                    result = WeaponSkill(Torcleaver, ctx.Hostile);
                    return true;
                }
                return false;
            case 12:
                if (!ctx.Frame.AoeDisabled && ctx.Level >= DeliriumComboLevel && ctx.DeliriumNewStacks > 0 && ctx.Hits > 0
                    && Ready(ctx.Frame, Impalement))
                {
                    result = WeaponSkill(Impalement, ctx.Hostile);
                    return true;
                }
                return false;
            case 13:
                if (ctx.DisesteemReady)
                {
                    result = IntentBuild.Gcd(Disesteem.Key, ctx.Hostile);
                    return true;
                }
                return false;
            default:
                return false;
        }
    }

    /// <summary>按动作编码零分配分发暗黑骑士 oGCD 技能。</summary>
    internal static bool TryDispatchOgcdByCode(in DarkKnightOgcdContext ctx, int actionCode, out ResolverResult result)
    {
        result = ResolverResult.NoDecision;
        if (ctx.NeedInitialDarkside)
            return false;

        switch (actionCode)
        {
            case 101:
                if (!ctx.Frame.BurstDisabled && !ctx.HoldBurstForDyingTrash && ctx.HasUptime
                    && Ready(ctx.Frame, LivingShadow))
                {
                    result = SelfOgcd(LivingShadow);
                    return true;
                }
                return false;
            case 102:
                if (DarkKnightOgcdRules.IsPotionReady(in ctx))
                {
                    result = IntentBuild.Potion(Potion.Key);
                    return true;
                }
                return false;
            case 103:
                if (!ctx.Frame.BurstDisabled && !ctx.HoldBurstForDyingTrash && ctx.HasUptime
                    && (ctx.Melee || ctx.Hits > 0 || ctx.Level < DeliriumLevel)
                    && Ready(ctx.Frame, BloodWeapon))
                {
                    result = SelfOgcd(BloodWeapon);
                    return true;
                }
                return false;
            case 104:
                if (!ctx.Frame.BurstDisabled && !ctx.HoldBurstForDyingTrash && ctx.HasUptime
                    && (!ctx.IsDungeonTrash || ctx.IsSettled)
                    && (ctx.Hits > 0 || ctx.Melee)
                    && Ready(ctx.Frame, SaltedEarth))
                {
                    result = SelfOgcd(SaltedEarth);
                    return true;
                }
                return false;
            case 105:
                if (!ctx.Frame.BurstDisabled && ctx.HasUptime
                    && HasStatus(ctx.Frame, SaltedEarthStatus)
                    && Ready(ctx.Frame, SaltAndDarkness))
                {
                    result = SelfOgcd(SaltAndDarkness);
                    return true;
                }
                return false;
            case 106:
                if (!ctx.HoldBurstForDyingTrash
                    && ReadyOnTarget(ctx.Frame, CarveAndSpit, ctx.Target, ctx.WithinMeleeRange))
                {
                    result = IntentBuild.Ogcd(CarveAndSpit.Key, target: ctx.Hostile);
                    return true;
                }
                return false;
            case 107:
                if (!ctx.Frame.AoeDisabled && !ctx.HoldBurstForDyingTrash
                    && ReadyOnTarget(ctx.Frame, AbyssalDrain, ctx.Target, ctx.WithinRangedReach))
                {
                    result = IntentBuild.Ogcd(AbyssalDrain.Key, target: ctx.Hostile);
                    return true;
                }
                return false;
            case 108:
                if (!ctx.Frame.BurstDisabled && !ctx.Frame.AoeDisabled && ctx.DarksideMs > 0
                    && ReadyOnTarget(ctx.Frame, Shadowbringer, ctx.Target, ctx.WithinLineLength))
                {
                    result = IntentBuild.Ogcd(Shadowbringer.Key, target: ctx.Hostile);
                    return true;
                }
                return false;
            case 109:
                if (!ctx.DarksidePending && (ctx.HasDarkArts || ctx.Mp >= DarkArtsMpCost)
                    && ReadyOnTarget(ctx.Frame, EdgeOfDarkness, ctx.Target, ctx.WithinMeleeRange))
                {
                    result = IntentBuild.Ogcd(EdgeOfDarkness.Key, target: ctx.Hostile);
                    return true;
                }
                return false;
            case 110:
                if (!ctx.Frame.AoeDisabled && !ctx.DarksidePending && (ctx.HasDarkArts || ctx.Mp >= DarkArtsMpCost)
                    && ReadyOnTarget(ctx.Frame, FloodOfDarkness, ctx.Target, ctx.WithinLineLength))
                {
                    result = IntentBuild.Ogcd(FloodOfDarkness.Key, target: ctx.Hostile);
                    return true;
                }
                return false;
            default:
                return false;
        }
    }

    private static uint LastComboId(ICombatFrame frame) =>
        frame.Player.Combo is { RemainingMs: > 0 } active ? active.LastActionId : 0;

    private static float ClampGcds(long ms, long gcdMs) =>
        ms == long.MaxValue ? 120f : Math.Min(120f, Math.Max(0L, ms) / (float)gcdMs);
}
