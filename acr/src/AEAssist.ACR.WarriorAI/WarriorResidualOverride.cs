using System.Diagnostics.CodeAnalysis;
using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist.ACR.WarriorAI.WarriorPolicy;
using static AEAssist4.Jobs.Warrior.WarriorActions;
using static AEAssist4.Jobs.Warrior.WarriorJobFacts;

namespace AEAssist.ACR.WarriorAI;

/// <summary>
/// 战士残差候选规则热加载与零分配求值器：
/// 供离线 <c>eval-worker</c> / <c>optimize-acr</c> 通过纯基元数组注入候选残差规则，并在未激活时零开销直通。
/// </summary>
[SuppressMessage("AEAssist4", "AEAS0011", Justification = "Offline eval-worker candidate rule override seam; initialized once before combat enable on the framework thread.")]
internal static class WarriorResidualOverride
{
    private static int _ruleCount;
    private static bool _hasSuppressRules;
    private static int[] _laneAndActionCodes = [];
    private static int[] _rulePredCounts = [];
    private static int[] _featIdx = [];
    private static int[] _ops = [];
    private static float[] _thresholds = [];

    /// <summary>战士 GCD 残差特征名表（与 <see cref="EvaluateGcdFeature"/> 索引 0..33 一一对应）。</summary>
    public static readonly string[] GcdFeatureNames =
    [
        "level",                  // 0
        "hits",                   // 1
        "within_melee",           // 2
        "within_combat_reach",    // 3
        "within_ranged",          // 4
        "distance_yalms",         // 5
        "beast",                  // 6
        "tempest_rem_gcds",       // 7
        "has_tempest",            // 8
        "release_stacks",         // 9
        "release_rem_gcds",       // 10
        "has_berserk",            // 11
        "has_chaos",              // 12
        "chaos_rem_gcds",         // 13
        "has_rend_ready",         // 14
        "rend_rem_gcds",          // 15
        "has_ruination_ready",    // 16
        "ruination_rem_gcds",     // 17
        "has_wrath_ready",        // 18
        "combo_step",             // 19
        "combo_overflow",         // 20
        "burst_cd_gcds",          // 21
        "infuriate_charges",      // 22
        "infuriate_cap_gcds",     // 23
        "onslaught_charges",      // 24
        "onslaught_cap_gcds",     // 25
        "in_own_burst",           // 26
        "raid_rem_gcds",          // 27
        "raid_expected_in_gcds",  // 28
        "expected_soon",          // 29
        "fight_rem_gcds",         // 30
        "downtime_in_gcds",       // 31
        "is_moving",              // 32
        "hold_non_expiring_rend", // 33
    ];

    /// <summary>战士 oGCD 残差特征名表（与 <see cref="EvaluateOgcdFeature"/> 索引 0..33 一一对应）。</summary>
    public static readonly string[] OgcdFeatureNames =
    [
        "level",                  // 0
        "hits",                   // 1
        "within_melee",           // 2
        "within_combat_reach",    // 3
        "within_ranged",          // 4
        "distance_yalms",         // 5
        "beast",                  // 6
        "tempest_rem_gcds",       // 7
        "has_tempest",            // 8
        "releasing",              // 9
        "has_berserk",            // 10
        "has_chaos",              // 11
        "has_rend_ready",         // 12
        "has_ruination_ready",    // 13
        "has_wrath_ready",        // 14
        "wrath_rem_gcds",         // 15
        "burst_cd_gcds",          // 16
        "infuriate_charges",      // 17
        "infuriate_cap_gcds",     // 18
        "onslaught_charges",      // 19
        "onslaught_cap_gcds",     // 20
        "upheaval_cd_gcds",       // 21
        "in_own_burst",           // 22
        "raid_rem_gcds",          // 23
        "raid_expected_in_gcds",  // 24
        "expected_soon",          // 25
        "has_party_buffer",       // 26
        "gcd_rem_gcds",           // 27
        "fight_rem_gcds",         // 28
        "downtime_in_gcds",       // 29
        "is_moving",              // 30
        "is_settled",             // 31
        "potion_ready",           // 32
        "dash_safe",              // 33
    ];

    /// <summary>当前是否已注入有效的候选残差规则。</summary>
    public static bool IsActive => _ruleCount > 0;

    /// <summary>当前注入的残差规则中是否包含 oGCD 抑制规则。</summary>
    public static bool HasSuppressRules => _hasSuppressRules;

    /// <summary>将标准 <c>lane + actionKey</c> 映射为战士残差动作编码。</summary>
    public static int ResolveLaneAndActionCode(string lane, string actionKey)
    {
        var normLane = lane.Trim().ToLowerInvariant();
        var normKey = actionKey.Trim().ToLowerInvariant();

        if (normLane is "suppress-ogcd" or "suppress")
        {
            return normKey switch
            {
                "primal-wrath" or "wrath" => -1,
                "inner-release" or "berserk" => -2,
                "potion" => -3,
                "infuriate" => -4,
                "upheaval" or "orogeny" or "upheaval-orogeny" => -5,
                "onslaught" => -6,
                _ => throw new ArgumentException($"Unsupported WAR suppress-ogcd action key '{actionKey}'."),
            };
        }

        if (normLane == "ogcd")
        {
            return normKey switch
            {
                "primal-wrath" or "wrath" => 101,
                "inner-release" or "berserk" => 102,
                "potion" => 103,
                "infuriate" => 104,
                "upheaval" => 105,
                "orogeny" => 106,
                "onslaught" => 107,
                _ => throw new ArgumentException($"Unsupported WAR oGCD residual action key '{actionKey}'."),
            };
        }

        return normKey switch
        {
            "heavy-swing" => 1,
            "maim" => 2,
            "storms-path" => 3,
            "storms-eye" => 4,
            "overpower" => 5,
            "mythril-tempest" => 6,
            "fell-cleave" or "inner-beast" => 7,
            "decimate" or "steel-cyclone" => 8,
            "inner-chaos" => 9,
            "chaotic-cyclone" => 10,
            "primal-rend" => 11,
            "primal-ruination" => 12,
            "tomahawk" => 13,
            _ => throw new ArgumentException($"Unsupported WAR GCD residual action key '{actionKey}'."),
        };
    }

    /// <summary>通过纯基元数组设置候选残差规则（1..99 为 GCD，101..199 为 oGCD，-1..-6 为 oGCD 抑制位）。</summary>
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

    /// <summary>清空当前注入的所有残差候选规则（别名兼容）。</summary>
    internal static void Clear() => ClearCandidateRules();

    /// <summary>求值注入的残差 GCD 规则表。</summary>
    public static ResolverResult EvaluateGcd(in WarriorGcdContext ctx)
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
    public static ResolverResult EvaluateOgcd(in WarriorOgcdContext ctx)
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
    public static ulong GetSuppressedOgcdMask(in WarriorOgcdContext ctx)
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

    private static bool MatchesGcdPredicates(in WarriorGcdContext ctx, int offset, int predCount)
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

    private static bool MatchesOgcdPredicates(in WarriorOgcdContext ctx, int offset, int predCount)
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

    /// <summary>按索引提取战士 GCD 帧特征（零堆分配纯标量求值）。</summary>
    internal static float EvaluateGcdFeature(in WarriorGcdContext ctx, int featureIndex)
    {
        var gcdMs = Math.Max(1_000L, ctx.GcdMs);
        switch (featureIndex)
        {
            case 0: return ctx.Level;
            case 1: return ctx.Hits;
            case 2: return ctx.WithinMeleeRange ? 1f : 0f;
            case 3: return ctx.WithinCombatReach ? 1f : 0f;
            case 4: return ctx.WithinRangedReach ? 1f : 0f;
            case 5: return ctx.Distance ?? 99f;
            case 6: return ctx.Beast ?? 0;
            case 7: return ClampGcds(ctx.TempestRemainingMs, gcdMs);
            case 8: return ctx.TempestRemainingMs > 0 ? 1f : 0f;
            case 9: return ctx.ReleaseStacks;
            case 10: return ClampGcds(ctx.ReleaseRemainingMs ?? 0L, gcdMs);
            case 11: return HasStatus(ctx.Frame, BerserkStatus) ? 1f : 0f;
            case 12: return HasStatus(ctx.Frame, NascentChaosStatus) ? 1f : 0f;
            case 13: return ClampGcds(ctx.ChaosRemainingMs, gcdMs);
            case 14: return ctx.RendReady ? 1f : 0f;
            case 15: return ClampGcds(ctx.RendRemainingMs, gcdMs);
            case 16: return ctx.RuinationReady ? 1f : 0f;
            case 17: return ClampGcds(ctx.RuinationRemainingMs, gcdMs);
            case 18: return HasStatus(ctx.Frame, WrathReadyStatus) ? 1f : 0f;
            case 19: return WarriorMicroRollout.ReadComboStep(ctx.Frame);
            case 20: return ctx.Overflow ? 1f : 0f;
            case 21: return ClampGcds(FrameQuery.Action(ctx.Frame, Burst.Key)?.CooldownRemainingMs ?? long.MaxValue, gcdMs);
            case 22: return FrameQuery.Action(ctx.Frame, Infuriate.Key)?.CurrentCharges ?? 0;
            case 23:
            {
                var mini = WarriorMicroRollout.FromGcdContext(in ctx);
                return ClampGcds(WarriorMicroRollout.ComputeInfuriateTimeToCapMs(in mini), gcdMs);
            }
            case 24: return FrameQuery.Action(ctx.Frame, Onslaught.Key)?.CurrentCharges ?? 0;
            case 25:
            {
                var mini = WarriorMicroRollout.FromGcdContext(in ctx);
                return ClampGcds(WarriorMicroRollout.ComputeOnslaughtTimeToCapMs(in mini), gcdMs);
            }
            case 26: return ctx.InOwnBurst ? 1f : 0f;
            case 27: return ClampGcds(ctx.BurstClock.RemainingMs, gcdMs);
            case 28: return ClampGcds(ctx.BurstClock.ExpectedInMs ?? long.MaxValue, gcdMs);
            case 29: return ctx.ExpectedSoon ? 1f : 0f;
            case 30: return ClampGcds(ctx.FightRemainingMs, gcdMs);
            case 31: return ClampGcds(ctx.DowntimeInMs, gcdMs);
            case 32: return ctx.Frame.Player.IsMoving == true ? 1f : 0f;
            case 33: return ctx.HoldNonExpiringRend ? 1f : 0f;
            default: return 0f;
        }
    }

    /// <summary>按索引提取战士 oGCD 帧特征（零堆分配纯标量求值）。</summary>
    internal static float EvaluateOgcdFeature(in WarriorOgcdContext ctx, int featureIndex)
    {
        var gcdMs = Math.Max(1_000L, ctx.GcdMs);
        switch (featureIndex)
        {
            case 0: return ctx.Level;
            case 1: return ctx.Hits;
            case 2: return ctx.WithinMeleeRange ? 1f : 0f;
            case 3: return ctx.WithinCombatReach ? 1f : 0f;
            case 4: return ctx.WithinRangedReach ? 1f : 0f;
            case 5: return ctx.Distance ?? 99f;
            case 6: return ctx.Beast ?? 0;
            case 7: return ClampGcds(Remaining(ctx.Frame, TempestStatus), gcdMs);
            case 8: return ctx.HasTempest ? 1f : 0f;
            case 9: return ctx.Releasing ? 1f : 0f;
            case 10: return HasStatus(ctx.Frame, BerserkStatus) ? 1f : 0f;
            case 11: return HasStatus(ctx.Frame, NascentChaosStatus) ? 1f : 0f;
            case 12: return HasStatus(ctx.Frame, RendReadyStatus) ? 1f : 0f;
            case 13: return HasStatus(ctx.Frame, RuinationReadyStatus) ? 1f : 0f;
            case 14: return HasStatus(ctx.Frame, WrathReadyStatus) ? 1f : 0f;
            case 15: return ClampGcds(Remaining(ctx.Frame, WrathReadyStatus), gcdMs);
            case 16: return ClampGcds(FrameQuery.Action(ctx.Frame, Burst.Key)?.CooldownRemainingMs ?? long.MaxValue, gcdMs);
            case 17: return FrameQuery.Action(ctx.Frame, Infuriate.Key)?.CurrentCharges ?? 0;
            case 18:
            {
                var mini = WarriorMicroRollout.FromOgcdContext(in ctx);
                return ClampGcds(WarriorMicroRollout.ComputeInfuriateTimeToCapMs(in mini), gcdMs);
            }
            case 19: return FrameQuery.Action(ctx.Frame, Onslaught.Key)?.CurrentCharges ?? 0;
            case 20:
            {
                var mini = WarriorMicroRollout.FromOgcdContext(in ctx);
                return ClampGcds(WarriorMicroRollout.ComputeOnslaughtTimeToCapMs(in mini), gcdMs);
            }
            case 21: return ClampGcds(FrameQuery.Action(ctx.Frame, Upheaval.Key)?.CooldownRemainingMs ?? long.MaxValue, gcdMs);
            case 22: return ctx.InOwnBurst ? 1f : 0f;
            case 23: return ClampGcds(ctx.BurstClock.RemainingMs, gcdMs);
            case 24: return ClampGcds(ctx.BurstClock.ExpectedInMs ?? long.MaxValue, gcdMs);
            case 25: return ctx.ExpectedSoon ? 1f : 0f;
            case 26: return RaidBuffQuery.HasPartyBuffer(ctx.Frame) ? 1f : 0f;
            case 27: return ClampGcds(ctx.Frame.ExecutionWindow.GcdRemainingMs ?? 0L, gcdMs);
            case 28: return ClampGcds(ctx.FightRemainingMs, gcdMs);
            case 29: return ClampGcds(ctx.DowntimeInMs, gcdMs);
            case 30: return ctx.Frame.Player.IsMoving == true ? 1f : 0f;
            case 31: return ctx.IsSettled ? 1f : 0f;
            case 32:
            {
                var ready = ctx.Frame.AutoPotionEnabled
                    && BurstPotionGuard.CanUse(ctx.Frame, Potion.Key, ctx.Target, ctx.FightRemainingMs, ctx.DowntimeInMs);
                return ready ? 1f : 0f;
            }
            case 33:
            {
                var safe = ctx.Frame.WorldHints.IsDashSafe != false
                    && ctx.Frame.WorldHints.ImminentSpecialMode != WorldSpecialMode.NoMovement;
                return safe ? 1f : 0f;
            }
            default: return 0f;
        }
    }

    /// <summary>按动作编码零分配分发战士 GCD 技能。</summary>
    internal static bool TryDispatchGcdByCode(in WarriorGcdContext ctx, int actionCode, out ResolverResult result)
    {
        result = ResolverResult.NoDecision;
        switch (actionCode)
        {
            case 1:
                if (ReadyOnTarget(ctx.Frame, HeavySwing, ctx.Target, ctx.WithinMeleeRange))
                {
                    result = WeaponSkill(HeavySwing, ctx.Hostile);
                    return true;
                }
                return false;
            case 2:
                if (ReadyOnTarget(ctx.Frame, Maim, ctx.Target, ctx.WithinMeleeRange))
                {
                    result = WeaponSkill(Maim, ctx.Hostile);
                    return true;
                }
                return false;
            case 3:
                if (ReadyOnTarget(ctx.Frame, StormsPath, ctx.Target, ctx.WithinMeleeRange))
                {
                    result = WeaponSkill(StormsPath, ctx.Hostile);
                    return true;
                }
                return false;
            case 4:
                if (ReadyOnTarget(ctx.Frame, StormsEye, ctx.Target, ctx.WithinMeleeRange))
                {
                    result = WeaponSkill(StormsEye, ctx.Hostile);
                    return true;
                }
                return false;
            case 5:
                if (!ctx.Frame.AoeDisabled && ctx.Hits > 0 && Ready(ctx.Frame, Overpower))
                {
                    result = WeaponSkill(Overpower, ctx.Hostile);
                    return true;
                }
                return false;
            case 6:
                if (!ctx.Frame.AoeDisabled && ctx.Hits > 0 && Ready(ctx.Frame, Tempest))
                {
                    result = WeaponSkill(Tempest, ctx.Hostile);
                    return true;
                }
                return false;
            case 7:
                if ((ctx.Beast is >= BeastCost || ctx.ReleaseStacks > 0)
                    && ReadyOnTarget(ctx.Frame, SingleSpender, ctx.Target, ctx.WithinMeleeRange))
                {
                    result = WeaponSkill(SingleSpender, ctx.Hostile);
                    return true;
                }
                return false;
            case 8:
                if (!ctx.Frame.AoeDisabled
                    && ctx.Hits > 0
                    && (ctx.Beast is >= BeastCost || ctx.ReleaseStacks > 0)
                    && Ready(ctx.Frame, AreaSpender))
                {
                    result = WeaponSkill(AreaSpender, ctx.Hostile);
                    return true;
                }
                return false;
            case 9:
                if (ctx.Beast is >= BeastCost
                    && HasStatus(ctx.Frame, NascentChaosStatus)
                    && ReadyOnTarget(ctx.Frame, InnerChaos, ctx.Target, ctx.WithinMeleeRange))
                {
                    result = WeaponSkill(InnerChaos, ctx.Hostile);
                    return true;
                }
                return false;
            case 10:
                if (!ctx.Frame.AoeDisabled
                    && ctx.Hits > 0
                    && ctx.Beast is >= BeastCost
                    && HasStatus(ctx.Frame, NascentChaosStatus)
                    && Ready(ctx.Frame, ChaoticCyclone))
                {
                    result = WeaponSkill(ChaoticCyclone, ctx.Hostile);
                    return true;
                }
                return false;
            case 11:
                if (ctx.RendReady && !ctx.HoldNonExpiringRend)
                {
                    result = IntentBuild.Gcd(Rend.Key, ctx.Hostile);
                    return true;
                }
                return false;
            case 12:
                if (ctx.RuinationReady)
                {
                    result = IntentBuild.Gcd(Ruination.Key, ctx.Hostile);
                    return true;
                }
                return false;
            case 13:
                if (ctx.AllowTomahawk
                    && ReadyOnTarget(ctx.Frame, Tomahawk, ctx.Target, ctx.WithinRangedReach))
                {
                    result = IntentBuild.Gcd(Tomahawk.Key, ctx.Hostile);
                    return true;
                }
                return false;
            default:
                return false;
        }
    }

    /// <summary>按动作编码零分配分发战士 oGCD 技能。</summary>
    internal static bool TryDispatchOgcdByCode(in WarriorOgcdContext ctx, int actionCode, out ResolverResult result)
    {
        result = ResolverResult.NoDecision;
        switch (actionCode)
        {
            case 101:
                if (ctx.HasCircleTarget && HasStatus(ctx.Frame, WrathReadyStatus) && Ready(ctx.Frame, Wrath))
                {
                    result = SelfOgcd(Wrath);
                    return true;
                }
                return false;
            case 102:
                if (!ctx.Frame.BurstDisabled && !ctx.HoldBurstForDyingTrash && ctx.HasUptime
                    && (!ctx.CanApplyTempest || ctx.HasTempest)
                    && !ctx.Releasing && !HasStatus(ctx.Frame, BerserkStatus) && !HasStatus(ctx.Frame, WrathReadyStatus)
                    && Ready(ctx.Frame, Burst))
                {
                    result = SelfOgcd(Burst);
                    return true;
                }
                return false;
            case 103:
                if (ctx.Melee && ctx.Releasing
                    && ctx.Frame.AutoPotionEnabled
                    && BurstPotionGuard.CanUse(ctx.Frame, Potion.Key, ctx.Target, ctx.FightRemainingMs, ctx.DowntimeInMs))
                {
                    result = IntentBuild.Potion(Potion.Key);
                    return true;
                }
                return false;
            case 104:
                if ((ctx.HasUptime || ctx.WithinRangedReach)
                    && ctx.Beast is <= BeastCap - BeastCost
                    && !HasStatus(ctx.Frame, NascentChaosStatus)
                    && !PendingEffectQuery.IsTransitionPending(
                        ctx.Frame,
                        Infuriate.Key,
                        1_500,
                        ctx.Level >= ChaosLevel ? ChaosFollowUpIds : SpenderFollowUpIds)
                    && Ready(ctx.Frame, Infuriate))
                {
                    result = SelfOgcd(Infuriate);
                    return true;
                }
                return false;
            case 105:
                if (ctx.HasTempest && ReadyOnTarget(ctx.Frame, Upheaval, ctx.Target, ctx.WithinMeleeRange))
                {
                    result = IntentBuild.Ogcd(Upheaval.Key, target: ctx.Hostile);
                    return true;
                }
                return false;
            case 106:
                if (ctx.HasTempest && ctx.Hits > 0 && !ctx.Frame.AoeDisabled && Ready(ctx.Frame, Orogeny))
                {
                    result = SelfOgcd(Orogeny);
                    return true;
                }
                return false;
            case 107:
            {
                var holdMoving = ctx.Frame.Player.IsMoving == true
                    && SettingQuery.ReadBoolOrDefault(ctx.Context, WarriorSettings.HoldOnslaughtWhileMoving, true);
                if (ctx.HasTempest
                    && !holdMoving
                    && ctx.Frame.WorldHints.IsDashSafe != false
                    && ctx.Frame.WorldHints.ImminentSpecialMode != WorldSpecialMode.NoMovement
                    && ActionReadyQuery.CanSpendTankDashCharge(ctx.Context, FrameQuery.Action(ctx.Frame, Onslaught.Key)?.CurrentCharges)
                    && ReadyOnTarget(ctx.Frame, Onslaught, ctx.Target, ctx.WithinCombatReach))
                {
                    result = IntentBuild.Ogcd(Onslaught.Key, target: ctx.Hostile);
                    return true;
                }
                return false;
            }
            default:
                return false;
        }
    }

    private static float ClampGcds(long ms, long gcdMs) =>
        ms == long.MaxValue ? 120f : Math.Min(120f, Math.Max(0L, ms) / (float)gcdMs);
}
