using System.Diagnostics.CodeAnalysis;
using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist.ACR.ViperAI.ViperPolicy;
using static AEAssist4.Jobs.Viper.ViperActions;
using static AEAssist4.Jobs.Viper.ViperJobFacts;

namespace AEAssist.ACR.ViperAI;

/// <summary>
/// 蝰蛇剑士残差候选规则热加载与零分配求值器：
/// 供离线 <c>eval-worker</c> / <c>optimize-acr</c> 通过纯基元数组注入候选残差规则，并在未激活时零开销直通。
/// </summary>
[SuppressMessage("AEAssist4", "AEAS0011", Justification = "Offline eval-worker candidate rule override seam; initialized once before combat enable on the framework thread.")]
internal static class ViperResidualOverride
{
    private static int _ruleCount;
    private static bool _hasSuppressRules;
    private static int[] _laneAndActionCodes = [];
    private static int[] _rulePredCounts = [];
    private static int[] _featIdx = [];
    private static int[] _ops = [];
    private static float[] _thresholds = [];

    /// <summary>蝰蛇剑士 GCD 残差特征名表（与 <see cref="EvaluateGcdFeature"/> 索引 0..29 一一对应）。</summary>
    public static readonly string[] GcdFeatureNames =
    [
        "level",                      // 0
        "aoe_hits",                   // 1
        "within_melee",               // 2
        "melee_reach",                // 3
        "within_ranged",              // 4
        "distance_yalms",             // 5
        "rattling_coil",              // 6
        "coil_cap",                   // 7
        "serpent_offering",           // 8
        "anguine_tribute",            // 9
        "dread_combo",                // 10
        "in_reawaken",                // 11
        "ready_to_reawaken_gcds",     // 12
        "reawakened_gcds",            // 13
        "hunters_instinct_gcds",      // 14
        "swiftscaled_gcds",           // 15
        "medicated_gcds",             // 16
        "vice_charges",               // 17
        "vice_next_charge_gcds",      // 18
        "vice_time_to_cap_gcds",      // 19
        "ire_cd_gcds",                // 20
        "raid_rem_gcds",              // 21
        "raid_expected_in_gcds",      // 22
        "has_party_or_timeline_burst",// 23
        "in_own_burst",               // 24
        "fight_rem_gcds",             // 25
        "downtime_in_gcds",           // 26
        "has_pending_poised",         // 27
        "combo_near_finish",          // 28
        "will_vice_cap_in_reawaken",  // 29
    ];

    /// <summary>蝰蛇剑士 oGCD 残差特征名表（与 <see cref="EvaluateOgcdFeature"/> 索引 0..23 一一对应）。</summary>
    public static readonly string[] OgcdFeatureNames =
    [
        "level",                      // 0
        "aoe_hits",                   // 1
        "within_melee",               // 2
        "melee_reach",                // 3
        "distance_yalms",             // 4
        "rattling_coil",              // 5
        "coil_cap",                   // 6
        "serpent_offering",           // 7
        "in_reawaken",                // 8
        "ready_to_reawaken_gcds",     // 9
        "medicated_gcds",             // 10
        "ire_cd_gcds",                // 11
        "raid_rem_gcds",              // 12
        "raid_expected_in_gcds",      // 13
        "has_party_or_timeline_burst",// 14
        "gcd_rem_gcds",               // 15
        "fight_rem_gcds",             // 16
        "downtime_in_gcds",           // 17
        "potion_ready",               // 18
        "burst_observed",             // 19
        "burst_active",               // 20
        "since_last_burst_gcds",      // 21
        "until_next_burst_gcds",      // 22
        "has_pending_poised",         // 23
    ];

    /// <summary>当前是否已注入有效的候选残差规则。</summary>
    public static bool IsActive => _ruleCount > 0;

    /// <summary>当前注入的残差规则中是否包含 oGCD 抑制规则。</summary>
    public static bool HasSuppressRules => _hasSuppressRules;

    /// <summary>将标准 <c>lane + actionKey</c> 映射为蝰蛇剑士残差动作编码。</summary>
    public static int ResolveLaneAndActionCode(string lane, string actionKey)
    {
        var normLane = lane.Trim().ToLowerInvariant();
        var normKey = actionKey.Trim().ToLowerInvariant();

        if (normLane is "suppress-ogcd" or "suppress")
        {
            return normKey switch
            {
                "serpents-ire" => -1,
                "potion" => -2,
                "bloodbath" => -3,
                "uncoiled-twin" or "uncoiled-twinfang" or "uncoiled-twinblood" => -4,
                "bite-twin" or "twinfang-bite" or "twinblood-bite" => -5,
                "thresh-twin" or "twinfang-thresh" or "twinblood-thresh" => -6,
                _ => throw new ArgumentException($"Unsupported VPR suppress-ogcd action key '{actionKey}'."),
            };
        }

        if (normLane == "ogcd")
        {
            return normKey switch
            {
                "serpents-ire" => 101,
                "potion" => 102,
                "uncoiled-twinfang" => 103,
                "uncoiled-twinblood" => 104,
                "twinfang-bite" => 105,
                "twinblood-bite" => 106,
                "death-rattle" => 107,
                "first-legacy" => 108,
                "second-legacy" => 109,
                "third-legacy" => 110,
                "fourth-legacy" => 111,
                "bloodbath" => 112,
                _ => throw new ArgumentException($"Unsupported VPR oGCD residual action key '{actionKey}'."),
            };
        }

        return normKey switch
        {
            "steel-fangs" => 1,
            "reaving-fangs" => 2,
            "hunters-sting" => 3,
            "swiftskins-sting" => 4,
            "flanksting-strike" => 5,
            "flanksbane-fang" => 6,
            "hindsting-strike" => 7,
            "hindsbane-fang" => 8,
            "vicewinder" => 9,
            "hunters-coil" => 10,
            "swiftskins-coil" => 11,
            "reawaken" => 12,
            "uncoiled-fury" => 13,
            "writhing-snap" => 14,
            "first-generation" => 15,
            "second-generation" => 16,
            "third-generation" => 17,
            "fourth-generation" => 18,
            "ouroboros" => 19,
            "vicepit" => 20,
            "steel-maw" => 21,
            "reaving-maw" => 22,
            _ => throw new ArgumentException($"Unsupported VPR GCD residual action key '{actionKey}'."),
        };
    }

    /// <summary>通过纯基元数组设置候选残差规则（正值 1..99 为 GCD，101..199 为 oGCD，-1..-6 为 oGCD 抑制位）。</summary>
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
    public static ResolverResult EvaluateGcd(in ViperContext ctx)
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
    public static ResolverResult EvaluateOgcd(in ViperContext ctx)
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

    /// <summary>求值注入的残差 oGCD 抑制掩码（bits 0..5）。</summary>
    public static ulong GetSuppressedOgcdMask(in ViperContext ctx)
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
            if (code is >= -6 and <= -1 && MatchesOgcdPredicates(in ctx, predOffset, predCount))
                mask |= 1UL << (-code - 1);
            predOffset += predCount;
        }

        return mask;
    }

    private static bool MatchesGcdPredicates(in ViperContext ctx, int offset, int predCount)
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

    private static bool MatchesOgcdPredicates(in ViperContext ctx, int offset, int predCount)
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

    /// <summary>按索引读取与 <see cref="GcdFeatureNames"/> 1:1 对齐的蝰蛇剑士 GCD 特征值（零堆分配）。</summary>
    internal static float EvaluateGcdFeature(in ViperContext ctx, int featureIndex)
    {
        var mini = ctx.BuildMiniState();
        var gcdMs = Math.Max(1L, mini.BaseGcdMs);
        var comboLast = ctx.Frame.Player.Combo is { RemainingMs: > 0 } c ? c.LastActionId : 0u;
        var comboNearFinish = comboLast == HuntersSting.CanonicalId || comboLast == SwiftskinsSting.CanonicalId
            || comboLast == HuntersBite.CanonicalId || comboLast == SwiftskinsBite.CanonicalId;

        return featureIndex switch
        {
            0 => ctx.Level,
            1 => mini.AoeHits,
            2 => ctx.WithinMelee ? 1f : 0f,
            3 => ctx.MeleeReach ? 1f : 0f,
            4 => ctx.WithinRanged ? 1f : 0f,
            5 => ctx.Distance ?? 99f,
            6 => ctx.Gauge.RattlingCoilStacks,
            7 => ctx.CoilCap,
            8 => ctx.Gauge.SerpentOffering,
            9 => ctx.Gauge.AnguineTribute,
            10 => (int)ctx.Gauge.DreadCombo,
            11 => ctx.InReawakenWindow ? 1f : 0f,
            12 => mini.ReadyToReawakenMs / (float)gcdMs,
            13 => mini.ReawakenedMs / (float)gcdMs,
            14 => mini.HuntersInstinctMs / (float)gcdMs,
            15 => mini.SwiftscaledMs / (float)gcdMs,
            16 => mini.MedicatedMs / (float)gcdMs,
            17 => mini.ViceCharges,
            18 => mini.ViceNextChargeMs / (float)gcdMs,
            19 => ClampGcds(ViperMicroRollout.ComputeViceTimeToCapMs(in mini), gcdMs),
            20 => ClampGcds(mini.SerpentsIreCdMs, gcdMs),
            21 => mini.RaidRemainingMs / (float)gcdMs,
            22 => mini.RaidExpectedInMs >= int.MaxValue / 2 ? 999f : mini.RaidExpectedInMs / (float)gcdMs,
            23 => mini.HasPartyOrTimelineBurst ? 1f : 0f,
            24 => ctx.InOwnBurst ? 1f : 0f,
            25 => ClampGcds(ctx.FightRemainingMs, gcdMs),
            26 => ClampGcds(ctx.DowntimeInMs, gcdMs),
            27 => mini.HasPendingPoised ? 1f : 0f,
            28 => comboNearFinish ? 1f : 0f,
            29 => ViperMicroRollout.WillViceCapInReawaken(in mini) ? 1f : 0f,
            _ => 0f,
        };
    }

    /// <summary>按索引读取与 <see cref="OgcdFeatureNames"/> 1:1 对齐的蝰蛇剑士 oGCD 特征值（零堆分配）。</summary>
    internal static float EvaluateOgcdFeature(in ViperContext ctx, int featureIndex)
    {
        var mini = ctx.BuildMiniState();
        var gcdMs = Math.Max(1L, mini.BaseGcdMs);
        var clock = ctx.BurstClock;

        return featureIndex switch
        {
            0 => ctx.Level,
            1 => mini.AoeHits,
            2 => ctx.WithinMelee ? 1f : 0f,
            3 => ctx.MeleeReach ? 1f : 0f,
            4 => ctx.Distance ?? 99f,
            5 => ctx.Gauge.RattlingCoilStacks,
            6 => ctx.CoilCap,
            7 => ctx.Gauge.SerpentOffering,
            8 => ctx.InReawakenWindow ? 1f : 0f,
            9 => mini.ReadyToReawakenMs / (float)gcdMs,
            10 => mini.MedicatedMs / (float)gcdMs,
            11 => ClampGcds(mini.SerpentsIreCdMs, gcdMs),
            12 => mini.RaidRemainingMs / (float)gcdMs,
            13 => mini.RaidExpectedInMs >= int.MaxValue / 2 ? 999f : mini.RaidExpectedInMs / (float)gcdMs,
            14 => mini.HasPartyOrTimelineBurst ? 1f : 0f,
            15 => mini.GcdRemainingMs / (float)gcdMs,
            16 => ClampGcds(ctx.FightRemainingMs, gcdMs),
            17 => ClampGcds(ctx.DowntimeInMs, gcdMs),
            18 => IsViperPotionReady(in ctx) ? 1f : 0f,
            19 => clock.HasObservedBurst ? 1f : 0f,
            20 => clock.InActiveBurst ? 1f : 0f,
            21 => clock.SinceLastBurstStartMs is { } since ? since / (float)gcdMs : -1f,
            22 => clock.UntilNextBurstStartMs >= 999_000L ? 999f : clock.UntilNextBurstStartMs / (float)gcdMs,
            23 => mini.HasPendingPoised ? 1f : 0f,
            _ => 0f,
        };
    }

    /// <summary>按动作编码零分配分发蝰蛇剑士 GCD 技能。</summary>
    internal static bool TryDispatchGcdByCode(in ViperContext ctx, int actionCode, out ResolverResult result)
    {
        result = ResolverResult.NoDecision;
        if (!ctx.HasTarget && actionCode is not (12 or 20 or 21 or 22))
            return false;

        switch (actionCode)
        {
            case 1:
                if (ReadyOnTarget(ctx.Frame, SteelFangs, in ctx.Target, ctx.WithinMelee, ctx.Native, ctx.Forecast))
                {
                    result = WeaponSkill(SteelFangs, ctx.Hostile);
                    return true;
                }
                return false;
            case 2:
                if (ctx.Level >= ReavingFangsLevel && ReadyOnTarget(ctx.Frame, ReavingFangs, in ctx.Target, ctx.WithinMelee, ctx.Native, ctx.Forecast))
                {
                    result = WeaponSkill(ReavingFangs, ctx.Hostile);
                    return true;
                }
                return false;
            case 3:
                if (ctx.Level >= HuntersStingLevel && ReadyOnTarget(ctx.Frame, HuntersSting, in ctx.Target, ctx.WithinMelee, ctx.Native, ctx.Forecast))
                {
                    result = WeaponSkill(HuntersSting, ctx.Hostile);
                    return true;
                }
                return false;
            case 4:
                if (ctx.Level >= SwiftskinsStingLevel && ReadyOnTarget(ctx.Frame, SwiftskinsSting, in ctx.Target, ctx.WithinMelee, ctx.Native, ctx.Forecast))
                {
                    result = WeaponSkill(SwiftskinsSting, ctx.Hostile);
                    return true;
                }
                return false;
            case 5:
                if (ctx.Level >= FinisherLevel && ReadyOnTarget(ctx.Frame, FlankstingStrike, in ctx.Target, ctx.WithinMelee, ctx.Native, ctx.Forecast))
                {
                    result = WeaponSkill(FlankstingStrike, ctx.Hostile);
                    return true;
                }
                return false;
            case 6:
                if (ctx.Level >= FinisherLevel && ReadyOnTarget(ctx.Frame, FlanksbaneFang, in ctx.Target, ctx.WithinMelee, ctx.Native, ctx.Forecast))
                {
                    result = WeaponSkill(FlanksbaneFang, ctx.Hostile);
                    return true;
                }
                return false;
            case 7:
                if (ctx.Level >= FinisherLevel && ReadyOnTarget(ctx.Frame, HindstingStrike, in ctx.Target, ctx.WithinMelee, ctx.Native, ctx.Forecast))
                {
                    result = WeaponSkill(HindstingStrike, ctx.Hostile);
                    return true;
                }
                return false;
            case 8:
                if (ctx.Level >= FinisherLevel && ReadyOnTarget(ctx.Frame, HindsbaneFang, in ctx.Target, ctx.WithinMelee, ctx.Native, ctx.Forecast))
                {
                    result = WeaponSkill(HindsbaneFang, ctx.Hostile);
                    return true;
                }
                return false;
            case 9:
                if (!ctx.IsSerpentsIrePending && ctx.Level >= VicewinderLevel
                    && ReadyOnTarget(ctx.Frame, Vicewinder, in ctx.Target, ctx.WithinMelee, ctx.Native, ctx.Forecast))
                {
                    result = WeaponSkill(Vicewinder, ctx.Hostile);
                    return true;
                }
                return false;
            case 10:
                if (ReadyOnTarget(ctx.Frame, HuntersCoil, in ctx.Target, ctx.WithinMelee, ctx.Native, ctx.Forecast))
                {
                    result = WeaponSkill(HuntersCoil, ctx.Hostile);
                    return true;
                }
                return false;
            case 11:
                if (ReadyOnTarget(ctx.Frame, SwiftskinsCoil, in ctx.Target, ctx.WithinMelee, ctx.Native, ctx.Forecast))
                {
                    result = WeaponSkill(SwiftskinsCoil, ctx.Hostile);
                    return true;
                }
                return false;
            case 12:
                if (!ctx.Frame.BurstDisabled && !ctx.PackDying && ctx.Level >= ReawakenLevel && ctx.MeleeReach
                    && Ready(ctx.Frame, Reawaken, forecast: ctx.Forecast))
                {
                    result = IntentBuild.Gcd(Reawaken.Key, ActionTarget.Self);
                    return true;
                }
                return false;
            case 13:
                if (ctx.Level >= UncoiledFuryLevel && ctx.Gauge.RattlingCoilStacks > 0
                    && !HasPendingPoised(ctx.Frame, ctx.Level)
                    && ReadyOnTarget(ctx.Frame, UncoiledFury, in ctx.Target, ctx.WithinRanged, ctx.Native, ctx.Forecast))
                {
                    result = IntentBuild.Gcd(UncoiledFury.Key, ctx.Hostile);
                    return true;
                }
                return false;
            case 14:
                if (ctx.Level >= WrithingSnapLevel
                    && ReadyOnTarget(ctx.Frame, WrithingSnap, in ctx.Target, ctx.WithinRanged, ctx.Native, ctx.Forecast))
                {
                    result = IntentBuild.Gcd(WrithingSnap.Key, ctx.Hostile);
                    return true;
                }
                return false;
            case 15:
                if (ctx.Level >= ReawakenLevel && ReadyOnTarget(ctx.Frame, FirstGeneration, in ctx.Target, ctx.WithinMelee, ctx.Native, ctx.Forecast))
                {
                    result = WeaponSkill(FirstGeneration, ctx.Hostile);
                    return true;
                }
                return false;
            case 16:
                if (ctx.Level >= ReawakenLevel && ReadyOnTarget(ctx.Frame, SecondGeneration, in ctx.Target, ctx.WithinMelee, ctx.Native, ctx.Forecast))
                {
                    result = WeaponSkill(SecondGeneration, ctx.Hostile);
                    return true;
                }
                return false;
            case 17:
                if (ctx.Level >= ReawakenLevel && ReadyOnTarget(ctx.Frame, ThirdGeneration, in ctx.Target, ctx.WithinMelee, ctx.Native, ctx.Forecast))
                {
                    result = WeaponSkill(ThirdGeneration, ctx.Hostile);
                    return true;
                }
                return false;
            case 18:
                if (ctx.Level >= ReawakenLevel && ReadyOnTarget(ctx.Frame, FourthGeneration, in ctx.Target, ctx.WithinMelee, ctx.Native, ctx.Forecast))
                {
                    result = WeaponSkill(FourthGeneration, ctx.Hostile);
                    return true;
                }
                return false;
            case 19:
                if (ctx.Level >= OuroborosLevel && ReadyOnTarget(ctx.Frame, Ouroboros, in ctx.Target, ctx.WithinMelee, ctx.Native, ctx.Forecast))
                {
                    result = WeaponSkill(Ouroboros, ctx.Hostile);
                    return true;
                }
                return false;
            case 20:
                if (!ctx.Frame.AoeDisabled && !ctx.IsSerpentsIrePending && ctx.Level >= VicepitLevel && ctx.AoeHits > 0
                    && Ready(ctx.Frame, Vicepit, forecast: ctx.Forecast))
                {
                    result = IntentBuild.Gcd(Vicepit.Key, ActionTarget.Self);
                    return true;
                }
                return false;
            case 21:
                if (!ctx.Frame.AoeDisabled && ctx.Level >= SteelMawLevel && ctx.AoeHits > 0
                    && Ready(ctx.Frame, SteelMaw, forecast: ctx.Forecast))
                {
                    result = IntentBuild.Gcd(SteelMaw.Key, ActionTarget.Self);
                    return true;
                }
                return false;
            case 22:
                if (!ctx.Frame.AoeDisabled && ctx.Level >= ReavingMawLevel && ctx.AoeHits > 0
                    && Ready(ctx.Frame, ReavingMaw, forecast: ctx.Forecast))
                {
                    result = IntentBuild.Gcd(ReavingMaw.Key, ActionTarget.Self);
                    return true;
                }
                return false;
            default:
                return false;
        }
    }

    /// <summary>按动作编码零分配分发蝰蛇剑士 oGCD 技能。</summary>
    internal static bool TryDispatchOgcdByCode(in ViperContext ctx, int actionCode, out ResolverResult result)
    {
        result = ResolverResult.NoDecision;
        switch (actionCode)
        {
            case 101:
                if (!ctx.Frame.BurstDisabled && !ctx.PackDying && ctx.Level >= SerpentsIreLevel
                    && !HasStatus(ctx.Frame, ReadyToReawakenStatus) && !ctx.IsSerpentsIrePending
                    && Ready(ctx.Frame, SerpentsIre))
                {
                    result = SelfOgcd(SerpentsIre);
                    return true;
                }
                return false;
            case 102:
                if (IsViperPotionReady(in ctx))
                {
                    result = IntentBuild.Potion(Potion.Key);
                    return true;
                }
                return false;
            case 103:
                if (ctx.HasTarget && HasStatus(ctx.Frame, PoisedForTwinfangStatus)
                    && ReadyOnTarget(ctx.Frame, UncoiledTwinfang, in ctx.Target, ctx.WithinRanged, ctx.Native))
                {
                    result = IntentBuild.Ogcd(UncoiledTwinfang.Key, target: ctx.Hostile);
                    return true;
                }
                return false;
            case 104:
                if (ctx.HasTarget && HasStatus(ctx.Frame, PoisedForTwinbloodStatus)
                    && ReadyOnTarget(ctx.Frame, UncoiledTwinblood, in ctx.Target, ctx.WithinRanged, ctx.Native))
                {
                    result = IntentBuild.Ogcd(UncoiledTwinblood.Key, target: ctx.Hostile);
                    return true;
                }
                return false;
            case 105:
                if (ctx.HasTarget && ReadyOnTarget(ctx.Frame, TwinfangBite, in ctx.Target, ctx.WithinFollowup, ctx.Native))
                {
                    result = IntentBuild.Ogcd(TwinfangBite.Key, target: ctx.Hostile);
                    return true;
                }
                return false;
            case 106:
                if (ctx.HasTarget && ReadyOnTarget(ctx.Frame, TwinbloodBite, in ctx.Target, ctx.WithinFollowup, ctx.Native))
                {
                    result = IntentBuild.Ogcd(TwinbloodBite.Key, target: ctx.Hostile);
                    return true;
                }
                return false;
            case 107:
                if (ctx.HasTarget && ctx.Gauge.SerpentCombo == ViperSerpentCombo.DeathRattle
                    && ReadyOnTarget(ctx.Frame, DeathRattle, in ctx.Target, ctx.WithinFollowup, ctx.Native))
                {
                    result = IntentBuild.Ogcd(DeathRattle.Key, target: ctx.Hostile);
                    return true;
                }
                return false;
            case 108:
                if (ctx.HasTarget && ctx.Gauge.SerpentCombo == ViperSerpentCombo.FirstLegacy
                    && ReadyOnTarget(ctx.Frame, FirstLegacy, in ctx.Target, ctx.WithinFollowup, ctx.Native))
                {
                    result = IntentBuild.Ogcd(FirstLegacy.Key, target: ctx.Hostile);
                    return true;
                }
                return false;
            case 109:
                if (ctx.HasTarget && ctx.Gauge.SerpentCombo == ViperSerpentCombo.SecondLegacy
                    && ReadyOnTarget(ctx.Frame, SecondLegacy, in ctx.Target, ctx.WithinFollowup, ctx.Native))
                {
                    result = IntentBuild.Ogcd(SecondLegacy.Key, target: ctx.Hostile);
                    return true;
                }
                return false;
            case 110:
                if (ctx.HasTarget && ctx.Gauge.SerpentCombo == ViperSerpentCombo.ThirdLegacy
                    && ReadyOnTarget(ctx.Frame, ThirdLegacy, in ctx.Target, ctx.WithinFollowup, ctx.Native))
                {
                    result = IntentBuild.Ogcd(ThirdLegacy.Key, target: ctx.Hostile);
                    return true;
                }
                return false;
            case 111:
                if (ctx.HasTarget && ctx.Gauge.SerpentCombo == ViperSerpentCombo.FourthLegacy
                    && ReadyOnTarget(ctx.Frame, FourthLegacy, in ctx.Target, ctx.WithinFollowup, ctx.Native))
                {
                    result = IntentBuild.Ogcd(FourthLegacy.Key, target: ctx.Hostile);
                    return true;
                }
                return false;
            case 112:
                if (ctx.Frame.AutoMitigationEnabled && ctx.Level >= BloodbathLevel
                    && (ctx.MeleeReach || ctx.AoeHits > 0) && Ready(ctx.Frame, Bloodbath))
                {
                    result = SelfOgcd(Bloodbath);
                    return true;
                }
                return false;
            default:
                return false;
        }
    }

    private static bool IsViperPotionReady(in ViperContext ctx) =>
        SettingQuery.ReadBoolOrDefault(ctx.CallbackContext, ViperSettings.Potion, false)
        && ctx.HasTarget
        && ctx.MeleeReach
        && BurstPotionGuard.CanUse(ctx.Frame, Potion.Key, in ctx.Target, ctx.FightRemainingMs, ctx.DowntimeInMs);

    private static float ClampGcds(long ms, long gcdMs) =>
        ms == long.MaxValue ? 120f : Math.Min(120f, Math.Max(0L, ms) / (float)gcdMs);
}
