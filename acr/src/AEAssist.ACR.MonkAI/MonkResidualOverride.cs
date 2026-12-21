using System.Diagnostics.CodeAnalysis;
using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Monk;

namespace AEAssist.ACR.MonkAI;

/// <summary>
/// 武僧残差候选规则热加载与零分配求值器：
/// 供离线 <c>eval-worker</c> / <c>optimize-acr</c> 通过纯基元数组注入候选残差规则，并在未激活时零开销直通。
/// </summary>
[SuppressMessage("AEAssist4", "AEAS0011", Justification = "Offline eval-worker candidate rule override seam; initialized once before combat enable on the framework thread.")]
internal static class MonkResidualOverride
{
    private static int _ruleCount;
    private static bool _hasSuppressRules;
    private static int[] _laneAndActionCodes = [];
    private static int[] _rulePredCounts = [];
    private static int[] _featIdx = [];
    private static int[] _ops = [];
    private static float[] _thresholds = [];

    /// <summary>当前是否已注入有效的候选残差规则。</summary>
    public static bool IsActive => _ruleCount > 0;

    /// <summary>当前注入的残差规则中是否包含 oGCD 抑制规则。</summary>
    public static bool HasSuppressRules => _hasSuppressRules;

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
    public static ResolverResult EvaluateGcd(in MonkGcdContext ctx)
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
    public static ResolverResult EvaluateOgcd(in MonkOgcdContext ctx)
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
    public static ulong GetSuppressedOgcdMask(in MonkOgcdContext ctx)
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

    private static bool MatchesGcdPredicates(in MonkGcdContext ctx, int offset, int predCount)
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

    private static bool MatchesOgcdPredicates(in MonkOgcdContext ctx, int offset, int predCount)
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

    /// <summary>按索引读取与 <c>EvalWorkerCommand.MonkGcdFeatureNames</c> 1:1 对齐的武僧 GCD 特征值（零堆分配）。</summary>
    internal static float EvaluateGcdFeature(in MonkGcdContext ctx, int featureIndex)
    {
        var g = ctx.Gauge;
        return featureIndex switch
        {
            0 => ctx.Level,
            1 => ctx.Hits,
            2 => ctx.WithinMeleeRange ? 1f : 0f,
            3 => ctx.MeleeReachable ? 1f : 0f,
            4 => ctx.PbStacks,
            5 => MonkPolicy.CountBeastChakras(in g),
            6 => MonkPolicy.IsAllSameBeastChakra(in g) ? 1f : 0f,
            7 => MonkPolicy.IsAllDistinctBeastChakra(in g) ? 1f : 0f,
            8 => MonkPolicy.HasBeastChakra(in g, MonkBeastChakra.OpoOpo) ? 1f : 0f,
            9 => MonkPolicy.HasBeastChakra(in g, MonkBeastChakra.Raptor) ? 1f : 0f,
            10 => MonkPolicy.HasBeastChakra(in g, MonkBeastChakra.Coeurl) ? 1f : 0f,
            11 => ctx.IsLunarNadiOpen ? 1f : 0f,
            12 => ctx.IsSolarNadiOpen ? 1f : 0f,
            13 => g.BlitzRemainingMs / (float)Math.Max(1L, ctx.GcdMs),
            14 => ctx.HasFormless ? 1f : 0f,
            15 => MonkPolicy.HasStatus(ctx.Frame, MonkJobFacts.OpoOpoFormStatus) ? 1f : 0f,
            16 => MonkPolicy.HasStatus(ctx.Frame, MonkJobFacts.RaptorFormStatus) ? 1f : 0f,
            17 => MonkPolicy.HasStatus(ctx.Frame, MonkJobFacts.CoeurlFormStatus) ? 1f : 0f,
            18 => g.OpoOpoFury,
            19 => g.RaptorFury,
            20 => g.CoeurlFury,
            21 => g.Chakra,
            22 => ctx.FiresReplyLeft / (float)Math.Max(1L, ctx.GcdMs),
            23 => ctx.WindsReplyLeft / (float)Math.Max(1L, ctx.GcdMs),
            24 => MonkPolicy.HasStatus(ctx.Frame, MonkJobFacts.RiddleOfFireStatus) ? 1f : 0f,
            25 => MonkPolicy.Remaining(ctx.Frame, MonkJobFacts.RiddleOfFireStatus) / (float)Math.Max(1L, ctx.GcdMs),
            26 => Math.Min(60f, (FrameQuery.Action(ctx.Frame, MonkActions.RiddleOfFire.Key)?.CooldownRemainingMs ?? 60_000L) / (float)Math.Max(1L, ctx.GcdMs)),
            27 => MonkPolicy.HasStatus(ctx.Frame, MonkJobFacts.BrotherhoodStatus) ? 1f : 0f,
            28 => ctx.HoldWindsForRof ? 1f : 0f,
            29 => ClampGcds(ctx.FightRemainingMs, ctx.GcdMs),
            30 => ClampGcds(ctx.DowntimeInMs, ctx.GcdMs),
            31 => ctx.BurstClock.HasOpenedBurst ? 1f : 0f,
            32 => ctx.BurstClock.InActiveBurst ? 1f : 0f,
            33 => SinceLastBurstGcds(ctx.BurstClock, ctx.GcdMs),
            34 => UntilNextBurstGcds(ctx.BurstClock, ctx.GcdMs),
            35 => IsFiresReplyReady(in ctx) ? 1f : 0f,
            36 => IsWindsReplyReady(in ctx) ? 1f : 0f,
            37 => IsSixSidedStarReady(in ctx) ? 1f : 0f,
            38 => ctx.PreferDoubleLunarOpener ? 1f : 0f,
            39 => (ctx.IsLunarNadiOpen && !ctx.IsSolarNadiOpen) ? 1f : 0f,
            40 => (ctx.IsLunarNadiOpen && !ctx.IsSolarNadiOpen && !ctx.PreferDoubleLunarOpener) ? 1f : 0f,
            41 => !MonkPolicy.HasBeastChakra(in g, MonkBeastChakra.OpoOpo) ? 1f : 0f,
            42 => !MonkPolicy.HasBeastChakra(in g, MonkBeastChakra.Raptor) ? 1f : 0f,
            43 => !MonkPolicy.HasBeastChakra(in g, MonkBeastChakra.Coeurl) ? 1f : 0f,
            44 => g.OpoOpoFury == 0 ? 1f : 0f,
            45 => g.RaptorFury == 0 ? 1f : 0f,
            46 => g.CoeurlFury == 0 ? 1f : 0f,
            47 => IsReplyUrgentGcd(in ctx) ? 1f : 0f,
            48 => IsInBurstWindowGcd(in ctx) ? 1f : 0f,
            49 => ctx.FinalGcdBeforeEndOrDowntime ? 1f : 0f,
            50 => MicroRolloutPbNextFormGcd(in ctx),
            _ => 0f,
        };
    }

    /// <summary>按索引读取与 <c>EvalWorkerCommand.MonkOgcdFeatureNames</c> 1:1 对齐的武僧 oGCD 特征值（零堆分配）。</summary>
    internal static float EvaluateOgcdFeature(in MonkOgcdContext ctx, int featureIndex)
    {
        var g = ctx.Gauge;
        return featureIndex switch
        {
            0 => ctx.Level,
            1 => ctx.HasUptime ? 1f : 0f,
            2 => ctx.WithinMeleeRange ? 1f : 0f,
            3 => g.Chakra,
            4 => ctx.ChakraLineHits,
            5 => MonkPolicy.CountBeastChakras(in g),
            6 => MonkPolicy.ReadPerfectBalanceStacks(ctx.Frame),
            7 => PbCharges(in ctx),
            8 => PbNextChargeGcds(in ctx),
            9 => MonkPolicy.Ready(ctx.Frame, MonkActions.PerfectBalance) ? 1f : 0f,
            10 => MonkPolicy.HasStatus(ctx.Frame, MonkJobFacts.FormlessFistStatus) ? 1f : 0f,
            11 => ctx.RofActive ? 1f : 0f,
            12 => RofRemGcdsOgcd(in ctx),
            13 => Math.Min(60f, ctx.RofCd / (float)Math.Max(1L, ctx.GcdMs)),
            14 => MonkPolicy.Ready(ctx.Frame, MonkActions.RiddleOfFire) ? 1f : 0f,
            15 => ctx.BrotherhoodActive ? 1f : 0f,
            16 => Math.Min(60f, ctx.BrotherhoodCd / (float)Math.Max(1L, ctx.GcdMs)),
            17 => MonkPolicy.Ready(ctx.Frame, MonkActions.Brotherhood) ? 1f : 0f,
            18 => IsMonkPotionReady(in ctx) ? 1f : 0f,
            19 => (ctx.Frame.ExecutionWindow.GcdRemainingMs ?? 0L) / (float)Math.Max(1L, ctx.GcdMs),
            20 => CanCompleteBlitzInRof(in ctx) ? 1f : 0f,
            21 => CanHoldPbForRof(in ctx) ? 1f : 0f,
            22 => IsPbPreBurstWindow(in ctx) ? 1f : 0f,
            23 => g.OpoOpoFury,
            24 => ctx.YieldChakraForBurst ? 1f : 0f,
            25 => ctx.WaitRowForRof ? 1f : 0f,
            26 => ClampGcds(ctx.FightRemainingMs, ctx.GcdMs),
            27 => ClampGcds(ctx.DowntimeInMs, ctx.GcdMs),
            28 => ctx.BurstClock.HasOpenedBurst ? 1f : 0f,
            29 => ctx.BurstClock.InActiveBurst ? 1f : 0f,
            30 => SinceLastBurstGcds(ctx.BurstClock, ctx.GcdMs),
            31 => UntilNextBurstGcds(ctx.BurstClock, ctx.GcdMs),
            32 => ctx.AllowBurstWindow ? 1f : 0f,
            33 => ctx.OpenerSettled ? 1f : 0f,
            34 => ctx.WaitForBrotherhood ? 1f : 0f,
            35 => ctx.WaitForExpectedSupport ? 1f : 0f,
            36 => IsInBurstWindowOgcd(in ctx) ? 1f : 0f,
            37 => IsPbChargeCappingSoon(in ctx) ? 1f : 0f,
            38 => IsPbOptimalWindow(in ctx) ? 1f : 0f,
            39 => (g.Chakra >= MonkJobFacts.ChakraCost && !ctx.YieldChakraForBurst) ? 1f : 0f,
            40 => IsRowGoodWindow(in ctx) ? 1f : 0f,
            41 => IsNearFightEndOrDtOgcd(in ctx) ? 1f : 0f,
            _ => 0f,
        };
    }

    /// <summary>按动作编码零分配分发武僧 GCD 技能。</summary>
    internal static bool TryDispatchGcdByCode(in MonkGcdContext ctx, int actionCode, out ResolverResult result)
    {
        result = ResolverResult.NoDecision;
        var g = ctx.Gauge;
        switch (actionCode)
        {
            case 1:
                if (MonkPolicy.ReadyOnTarget(ctx.Frame, MonkActions.Bootshine, ctx.Target, ctx.WithinMeleeRange, ctx.Forecast))
                {
                    result = MonkPolicy.WeaponSkill(MonkActions.Bootshine, ctx.Hostile);
                    return true;
                }
                return false;
            case 2:
                if (ctx.Level >= MonkJobFacts.DragonKickLevel
                    && MonkPolicy.ReadyOnTarget(ctx.Frame, MonkActions.DragonKick, ctx.Target, ctx.WithinMeleeRange, ctx.Forecast))
                {
                    result = MonkPolicy.WeaponSkill(MonkActions.DragonKick, ctx.Hostile);
                    return true;
                }
                return false;
            case 3:
                if (ctx.Level >= MonkJobFacts.TrueStrikeLevel
                    && MonkPolicy.ReadyOnTarget(ctx.Frame, MonkActions.TrueStrike, ctx.Target, ctx.WithinMeleeRange, ctx.Forecast))
                {
                    result = MonkPolicy.WeaponSkill(MonkActions.TrueStrike, ctx.Hostile);
                    return true;
                }
                return false;
            case 4:
                if (ctx.Level >= MonkJobFacts.TwinSnakesLevel
                    && MonkPolicy.ReadyOnTarget(ctx.Frame, MonkActions.TwinSnakes, ctx.Target, ctx.WithinMeleeRange, ctx.Forecast))
                {
                    result = MonkPolicy.WeaponSkill(MonkActions.TwinSnakes, ctx.Hostile);
                    return true;
                }
                return false;
            case 5:
                if (ctx.Level >= MonkJobFacts.SnapPunchLevel
                    && MonkPolicy.ReadyOnTarget(ctx.Frame, MonkActions.SnapPunch, ctx.Target, ctx.WithinMeleeRange, ctx.Forecast))
                {
                    result = MonkPolicy.WeaponSkill(MonkActions.SnapPunch, ctx.Hostile);
                    return true;
                }
                return false;
            case 6:
                if (ctx.Level >= MonkJobFacts.DemolishLevel
                    && MonkPolicy.ReadyOnTarget(ctx.Frame, MonkActions.Demolish, ctx.Target, ctx.WithinMeleeRange, ctx.Forecast))
                {
                    result = MonkPolicy.WeaponSkill(MonkActions.Demolish, ctx.Hostile);
                    return true;
                }
                return false;
            case 7:
                if (ctx.Level >= MonkJobFacts.ArmOfTheDestroyerLevel
                    && !ctx.Frame.AoeDisabled
                    && ctx.Hits > 0
                    && MonkPolicy.Ready(ctx.Frame, MonkActions.ArmOfTheDestroyer, ctx.Forecast))
                {
                    result = IntentBuild.Gcd(MonkActions.ArmOfTheDestroyer.Key, ActionTarget.Self);
                    return true;
                }
                return false;
            case 8:
                if (ctx.Level >= MonkJobFacts.FourPointFuryLevel
                    && !ctx.Frame.AoeDisabled
                    && ctx.Hits > 0
                    && MonkPolicy.Ready(ctx.Frame, MonkActions.FourPointFury, ctx.Forecast))
                {
                    result = IntentBuild.Gcd(MonkActions.FourPointFury.Key, ActionTarget.Self);
                    return true;
                }
                return false;
            case 9:
                if (ctx.Level >= MonkJobFacts.RockbreakerLevel
                    && !ctx.Frame.AoeDisabled
                    && ctx.Hits > 0
                    && MonkPolicy.Ready(ctx.Frame, MonkActions.Rockbreaker, ctx.Forecast))
                {
                    result = IntentBuild.Gcd(MonkActions.Rockbreaker.Key, ActionTarget.Self);
                    return true;
                }
                return false;
            case 10:
                if (ctx.Level >= MonkJobFacts.FiresReplyLevel && !ctx.ProtectPerfectBalance && IsFiresReplyReady(in ctx))
                {
                    result = IntentBuild.Gcd(MonkActions.FiresReply.Key, ctx.Hostile);
                    return true;
                }
                return false;
            case 11:
                if (ctx.Level >= MonkJobFacts.WindsReplyLevel && !ctx.ProtectPerfectBalance && IsWindsReplyReady(in ctx))
                {
                    result = IntentBuild.Gcd(MonkActions.WindsReply.Key, ctx.Hostile);
                    return true;
                }
                return false;
            case 12:
                if (IsSixSidedStarReady(in ctx))
                {
                    result = IntentBuild.Gcd(MonkActions.SixSidedStar.Key, ctx.Hostile);
                    return true;
                }
                return false;
            case 13:
                if (ctx.Level >= MonkJobFacts.MasterfulBlitzLevel
                    && MonkPolicy.CountBeastChakras(in g) >= MonkJobFacts.BeastChakraCount
                    && ctx.IsLunarNadiOpen
                    && ctx.IsSolarNadiOpen)
                {
                    var rush = ctx.Level >= MonkJobFacts.PhantomRushLevel ? MonkActions.PhantomRush : MonkActions.TornadoKick;
                    if (TryDispatchResolvedBlitz(in ctx, MonkJobFacts.PhantomRushId, MonkJobFacts.TornadoKickId, rush, selfTarget: false, out result))
                        return true;
                }
                return false;
            case 14:
                if (ctx.Level >= MonkJobFacts.MasterfulBlitzLevel
                    && MonkPolicy.CountBeastChakras(in g) >= MonkJobFacts.BeastChakraCount
                    && MonkPolicy.IsAllSameBeastChakra(in g)
                    && (ctx.Hits > 0 || ctx.MeleeReachable))
                {
                    var elixir = ctx.Level >= MonkJobFacts.BeastChakraMasteryLevel ? MonkActions.ElixirBurst : MonkActions.ElixirField;
                    if (TryDispatchResolvedBlitz(in ctx, MonkJobFacts.ElixirBurstId, MonkJobFacts.ElixirFieldId, elixir, selfTarget: true, out result))
                        return true;
                }
                return false;
            case 15:
                if (ctx.Level >= MonkJobFacts.MasterfulBlitzLevel
                    && MonkPolicy.CountBeastChakras(in g) >= MonkJobFacts.BeastChakraCount
                    && MonkPolicy.IsAllDistinctBeastChakra(in g)
                    && (ctx.Hits > 0 || ctx.MeleeReachable))
                {
                    var phoenix = ctx.Level >= MonkJobFacts.RisingPhoenixLevel ? MonkActions.RisingPhoenix : MonkActions.FlintStrike;
                    if (TryDispatchResolvedBlitz(in ctx, MonkJobFacts.RisingPhoenixId, MonkJobFacts.FlintStrikeId, phoenix, selfTarget: true, out result))
                        return true;
                }
                return false;
            case 16:
                if (ctx.Level >= MonkJobFacts.MasterfulBlitzLevel
                    && MonkPolicy.CountBeastChakras(in g) >= MonkJobFacts.BeastChakraCount
                    && TryDispatchResolvedBlitz(in ctx, MonkJobFacts.CelestialRevolutionId, 0u, MonkActions.CelestialRevolution, selfTarget: false, out result))
                {
                    return true;
                }
                return false;
            case 17:
                if (ctx.Level >= MonkJobFacts.FormShiftLevel
                    && !ctx.HasFormless
                    && MonkPolicy.Ready(ctx.Frame, MonkActions.FormShift, ctx.Forecast))
                {
                    result = IntentBuild.Gcd(MonkActions.FormShift.Key, ActionTarget.Self);
                    return true;
                }
                return false;
            case 18:
                if (ctx.Level >= MonkJobFacts.SteelPeakLevel
                    && g.Chakra < MonkJobFacts.ChakraCap
                    && MonkPolicy.Ready(ctx.Frame, MonkActions.SteeledMeditation, ctx.Forecast))
                {
                    result = IntentBuild.Gcd(MonkActions.SteeledMeditation.Key, ActionTarget.Self);
                    return true;
                }
                return false;
            default:
                return false;
        }
    }

    /// <summary>按动作编码零分配分发武僧 oGCD 技能。</summary>
    internal static bool TryDispatchOgcdByCode(in MonkOgcdContext ctx, int actionCode, out ResolverResult result)
    {
        result = ResolverResult.NoDecision;
        var g = ctx.Gauge;
        switch (actionCode)
        {
            case 101:
                if (ctx.AllowBurstWindow
                    && !ctx.HoldLongTrashBurst
                    && ctx.Level >= MonkJobFacts.BrotherhoodLevel
                    && !PartyBuffOverlapQuery.HasOtherPartyMemberBuff(ctx.Frame, MonkJobFacts.BrotherhoodStatus)
                    && ctx.FightRemainingMs > 5L * ctx.GcdMs
                    && ctx.DowntimeInMs > 5L * ctx.GcdMs
                    && MonkPolicy.Ready(ctx.Frame, MonkActions.Brotherhood))
                {
                    result = MonkPolicy.SelfOgcd(MonkActions.Brotherhood);
                    return true;
                }
                return false;
            case 102:
                if (ctx.AllowBurstWindow
                    && !ctx.HoldShortTrashBurst
                    && ctx.Level >= MonkJobFacts.RiddleOfFireLevel
                    && ctx.FightRemainingMs > 4L * ctx.GcdMs
                    && ctx.DowntimeInMs > 4L * ctx.GcdMs
                    && MonkPolicy.Ready(ctx.Frame, MonkActions.RiddleOfFire))
                {
                    result = MonkPolicy.SelfOgcd(MonkActions.RiddleOfFire);
                    return true;
                }
                return false;
            case 103:
                if (IsMonkPotionReady(in ctx))
                {
                    result = IntentBuild.Potion(MonkActions.Potion.Key);
                    return true;
                }
                return false;
            case 104:
                if (ctx.HasUptime
                    && ctx.Level >= MonkJobFacts.SteelPeakLevel
                    && g.Chakra >= MonkJobFacts.ChakraCost
                    && !MonkPolicy.IsChakraSpenderOnDebounce(ctx.Frame)
                    && MonkPolicy.ReadyOnTarget(ctx.Frame, MonkActions.SteelPeak, ctx.Target, ctx.WithinMeleeRange))
                {
                    result = IntentBuild.Ogcd(MonkActions.SteelPeak.Key, target: ctx.Hostile);
                    return true;
                }
                return false;
            case 105:
                if (!ctx.Frame.AoeDisabled
                    && ctx.Level >= MonkJobFacts.HowlingFistLevel
                    && g.Chakra >= MonkJobFacts.ChakraCost
                    && !MonkPolicy.IsChakraSpenderOnDebounce(ctx.Frame)
                    && MonkPolicy.ReadyOnTarget(ctx.Frame, MonkActions.HowlingFist, ctx.Target, ctx.Distance is <= MonkJobFacts.EnlightenmentLineLength))
                {
                    result = IntentBuild.Ogcd(MonkActions.HowlingFist.Key, target: ctx.Hostile);
                    return true;
                }
                return false;
            case 106:
                if (!ctx.Frame.BurstDisabled
                    && !ctx.HoldLongTrashBurst
                    && ctx.HasUptime
                    && ctx.Level >= MonkJobFacts.RiddleOfWindLevel
                    && ctx.FightRemainingMs > 3L * ctx.GcdMs
                    && ctx.DowntimeInMs > 3L * ctx.GcdMs
                    && MonkPolicy.Ready(ctx.Frame, MonkActions.RiddleOfWind))
                {
                    result = MonkPolicy.SelfOgcd(MonkActions.RiddleOfWind);
                    return true;
                }
                return false;
            case 107:
                if (ctx.HasUptime
                    && ctx.Level >= MonkJobFacts.PerfectBalanceLevel
                    && MonkPolicy.ReadPerfectBalanceStacks(ctx.Frame) == 0
                    && MonkPolicy.CountBeastChakras(in g) < MonkJobFacts.BeastChakraCount
                    && g.BlitzRemainingMs <= 0
                    && !MonkPolicy.IsPerfectBalanceRecentlyUsed(ctx.Frame)
                    && !ctx.BossNearlyDead
                    && MonkPolicy.Ready(ctx.Frame, MonkActions.PerfectBalance))
                {
                    result = MonkPolicy.SelfOgcd(MonkActions.PerfectBalance);
                    return true;
                }
                return false;
            default:
                return false;
        }
    }

    private static bool TryDispatchResolvedBlitz(
        in MonkGcdContext ctx,
        uint expectedId1,
        uint expectedId2,
        ActionCatalogEntry fallbackEntry,
        bool selfTarget,
        out ResolverResult result)
    {
        var blitzState = FrameQuery.Action(ctx.Frame, MonkActions.MasterfulBlitz.Key);
        var resolvedOk = ActionReadyQuery.TryReadyResolved(blitzState, MonkActions.MasterfulBlitz, ctx.Frame.AoeDisabled, out var resolvedId)
            || (ctx.Forecast && ActionReadyQuery.TryReadyByResolved(blitzState, MonkActions.MasterfulBlitz,
                Math.Max(0, ctx.Frame.ExecutionWindow.GcdRemainingMs ?? 0), ctx.Frame.AoeDisabled, out resolvedId));
        if (resolvedOk
            && (resolvedId == expectedId1 || (expectedId2 != 0 && resolvedId == expectedId2))
            && (selfTarget ? (ctx.Hits > 0 || ctx.MeleeReachable) : MonkPolicy.CanReach(ctx.Frame, MonkActions.MasterfulBlitz, ctx.Target, ctx.WithinMeleeRange)))
        {
            result = IntentBuild.Gcd(MonkActions.MasterfulBlitz.Key, selfTarget ? ActionTarget.Self : ctx.Hostile);
            return true;
        }

        var directReady = selfTarget
            ? (ctx.Hits > 0 || ctx.MeleeReachable) && MonkPolicy.Ready(ctx.Frame, fallbackEntry, ctx.Forecast)
            : MonkPolicy.ReadyOnTarget(ctx.Frame, fallbackEntry, ctx.Target, ctx.WithinMeleeRange, ctx.Forecast);
        if (directReady)
        {
            result = IntentBuild.Gcd(fallbackEntry.Key, selfTarget ? ActionTarget.Self : ctx.Hostile);
            return true;
        }

        result = ResolverResult.NoDecision;
        return false;
    }

    private static bool IsFiresReplyReady(in MonkGcdContext ctx) =>
        ctx.FiresReplyLeft > 0
        && MonkPolicy.ReadyOnTarget(ctx.Frame, MonkActions.FiresReply, ctx.Target, ctx.Distance is <= MonkJobFacts.FiresReplyRange, ctx.Forecast);

    private static bool IsWindsReplyReady(in MonkGcdContext ctx) =>
        ctx.WindsReplyLeft > 0
        && MonkPolicy.ReadyOnTarget(ctx.Frame, MonkActions.WindsReply, ctx.Target, ctx.Distance is <= MonkJobFacts.EnlightenmentLineLength, ctx.Forecast);

    private static bool IsSixSidedStarReady(in MonkGcdContext ctx) =>
        ctx.Level >= MonkJobFacts.SixSidedStarLevel
        && MonkPolicy.ReadyOnTarget(ctx.Frame, MonkActions.SixSidedStar, ctx.Target, ctx.WithinMeleeRange, ctx.Forecast);

    private static bool IsReplyUrgentGcd(in MonkGcdContext ctx) =>
        (ctx.FiresReplyLeft > 0 && ctx.FiresReplyLeft <= 2L * ctx.GcdMs + MonkPolicy.ProcMarginMs)
        || (ctx.WindsReplyLeft > 0 && ctx.WindsReplyLeft <= 2L * ctx.GcdMs + MonkPolicy.ProcMarginMs);

    private static bool IsInBurstWindowGcd(in MonkGcdContext ctx) =>
        MonkPolicy.HasStatus(ctx.Frame, MonkJobFacts.RiddleOfFireStatus)
        || MonkPolicy.HasStatus(ctx.Frame, MonkJobFacts.BrotherhoodStatus)
        || ctx.BurstClock.InActiveBurst;

    private static int MicroRolloutPbNextFormGcd(in MonkGcdContext ctx)
    {
        var g = ctx.Gauge;
        var bcCount = MonkPolicy.CountBeastChakras(in g);
        if (ctx.PbStacks <= 0 || bcCount >= MonkJobFacts.BeastChakraCount)
            return 0;

        var wantDistinct = ctx.IsLunarNadiOpen && !ctx.IsSolarNadiOpen && !ctx.PreferDoubleLunarOpener;
        if (!wantDistinct)
        {
            if (g.BeastChakra1 == MonkBeastChakra.None)
                return 1;
            if (g.BeastChakra2 == MonkBeastChakra.None || g.BeastChakra1 == g.BeastChakra2)
                return (int)g.BeastChakra1;
            if (!ctx.IsSolarNadiOpen)
            {
                if (g.BeastChakra1 != MonkBeastChakra.OpoOpo && g.BeastChakra2 != MonkBeastChakra.OpoOpo) return 1;
                if (g.BeastChakra1 != MonkBeastChakra.Raptor && g.BeastChakra2 != MonkBeastChakra.Raptor) return 2;
                return 3;
            }
            return 1;
        }

        if (!MonkPolicy.HasBeastChakra(in g, MonkBeastChakra.OpoOpo)) return 1;
        if (!MonkPolicy.HasBeastChakra(in g, MonkBeastChakra.Raptor)) return 2;
        if (!MonkPolicy.HasBeastChakra(in g, MonkBeastChakra.Coeurl)) return 3;
        return 1;
    }

    private static bool IsInBurstWindowOgcd(in MonkOgcdContext ctx) =>
        ctx.RofActive || ctx.BrotherhoodActive || ctx.BurstClock.InActiveBurst;

    private static bool IsPbChargeCappingSoon(in MonkOgcdContext ctx) =>
        MonkPolicy.NearChargeCap(FrameQuery.Action(ctx.Frame, MonkActions.PerfectBalance.Key), 2L * ctx.GcdMs);

    private static bool IsPbOptimalWindow(in MonkOgcdContext ctx)
    {
        var g = ctx.Gauge;
        var pbStacks = MonkPolicy.ReadPerfectBalanceStacks(ctx.Frame);
        var bcCount = MonkPolicy.CountBeastChakras(in g);
        if (!ctx.HasUptime
            || ctx.Level < MonkJobFacts.PerfectBalanceLevel
            || pbStacks != 0
            || bcCount >= MonkJobFacts.BeastChakraCount
            || g.BlitzRemainingMs > 0)
        {
            return false;
        }

        var pbState = FrameQuery.Action(ctx.Frame, MonkActions.PerfectBalance.Key);
        var rofRemainingMs = ctx.RofActive ? MonkPolicy.Remaining(ctx.Frame, MonkJobFacts.RiddleOfFireStatus) : 0L;
        var pbCharges = pbState?.CurrentCharges ?? 0;
        var nearCap3 = MonkPolicy.NearChargeCap(pbState, 3L * ctx.GcdMs);
        var nearCap1 = MonkPolicy.NearChargeCap(pbState, ctx.GcdMs);
        var mini = MonkMicroRollout.FromOgcdContext(in ctx, pbState, rofRemainingMs, bcCount, pbStacks);
        var rofCanCoverBlitz = ctx.Level < MonkJobFacts.MasterfulBlitzLevel
            || MonkMicroRollout.CanCompleteBlitzInsideRof(in mini)
            || (nearCap3 && !MonkMicroRollout.CanHoldForNextRofWithoutOvercap(in mini));
        var pbInBurst = ctx.Level < MonkJobFacts.RiddleOfFireLevel || (ctx.RofActive && rofCanCoverBlitz);
        var openerAfterFirstGcd = ctx.RofCd > 0
            || g.OpoOpoFury > 0
            || g.RaptorFury > 0
            || g.CoeurlFury > 0
            || ctx.BurstClock.HasOpenedBurst
            || ctx.Tracker.EngagementGcdCount >= 1
            || (ctx.Frame.ExecutionWindow.GcdRemainingMs ?? 0) > 0;
        var preBurstLeadMs = MonkMicroRollout.ComputeOptimalPbPreBurstLeadMs(in mini);
        var pbPreBurst = ctx.Level >= MonkJobFacts.RiddleOfFireLevel
            && !ctx.RofActive
            && ctx.AllowPerfectBalancePreBurstWindow
            && ctx.FightRemainingMs > 6L * ctx.GcdMs
            && ctx.DowntimeInMs > 6L * ctx.GcdMs
            && openerAfterFirstGcd
            && (pbCharges >= 2 || nearCap3 ? ctx.RofCd <= preBurstLeadMs : ctx.RofCd == 0);
        var pbOvercapSoon = nearCap1 && (ctx.Level < MonkJobFacts.RiddleOfFireLevel || ctx.RofCd > 7L * ctx.GcdMs + ctx.GcdMs / 2L);
        var pbFightEnd = ctx.FightEnding && ctx.FightRemainingMs >= 3L * ctx.GcdMs;
        return pbInBurst || pbPreBurst || pbOvercapSoon || pbFightEnd;
    }

    private static bool IsRowGoodWindow(in MonkOgcdContext ctx) =>
        !ctx.WaitRowForRof
        && ctx.OpenerSettled
        && ctx.FightRemainingMs > 3L * ctx.GcdMs
        && ctx.DowntimeInMs > 3L * ctx.GcdMs;

    private static bool IsNearFightEndOrDtOgcd(in MonkOgcdContext ctx) =>
        ctx.FightRemainingMs <= 4L * ctx.GcdMs
        || (ctx.DowntimeInMs > 0 && ctx.DowntimeInMs <= 4L * ctx.GcdMs);

    private static int PbCharges(in MonkOgcdContext ctx) =>
        FrameQuery.Action(ctx.Frame, MonkActions.PerfectBalance.Key)?.CurrentCharges ?? 0;

    private static float PbNextChargeGcds(in MonkOgcdContext ctx) =>
        (FrameQuery.Action(ctx.Frame, MonkActions.PerfectBalance.Key)?.NextChargeRemainingMs ?? 0L) / (float)Math.Max(1L, ctx.GcdMs);

    private static float RofRemGcdsOgcd(in MonkOgcdContext ctx) =>
        (ctx.RofActive ? MonkPolicy.Remaining(ctx.Frame, MonkJobFacts.RiddleOfFireStatus) : 0L) / (float)Math.Max(1L, ctx.GcdMs);

    private static bool IsMonkPotionReady(in MonkOgcdContext ctx) =>
        !ctx.Frame.BurstDisabled
        && !ctx.HoldLongTrashBurst
        && SettingQuery.ReadBoolOrDefault(ctx.Context, MonkSettings.Potion, false)
        && BurstPotionGuard.CanUse(ctx.Frame, MonkActions.Potion.Key, ctx.Target, ctx.FightRemainingMs, ctx.DowntimeInMs);

    private static MonkMiniState BuildMiniState(in MonkOgcdContext ctx)
    {
        var g = ctx.Gauge;
        var pbState = FrameQuery.Action(ctx.Frame, MonkActions.PerfectBalance.Key);
        var rofRem = ctx.RofActive ? MonkPolicy.Remaining(ctx.Frame, MonkJobFacts.RiddleOfFireStatus) : 0L;
        var bc = MonkPolicy.CountBeastChakras(in g);
        var pbStacks = MonkPolicy.ReadPerfectBalanceStacks(ctx.Frame);
        return MonkMicroRollout.FromOgcdContext(in ctx, pbState, rofRem, bc, pbStacks);
    }

    private static bool CanCompleteBlitzInRof(in MonkOgcdContext ctx)
    {
        var mini = BuildMiniState(in ctx);
        return MonkMicroRollout.CanCompleteBlitzInsideRof(in mini);
    }

    private static bool CanHoldPbForRof(in MonkOgcdContext ctx)
    {
        var mini = BuildMiniState(in ctx);
        return MonkMicroRollout.CanHoldForNextRofWithoutOvercap(in mini);
    }

    private static bool IsPbPreBurstWindow(in MonkOgcdContext ctx)
    {
        var mini = BuildMiniState(in ctx);
        return ctx.Level >= MonkJobFacts.RiddleOfFireLevel
            && !ctx.RofActive
            && ctx.RofCd <= MonkMicroRollout.ComputeOptimalPbPreBurstLeadMs(in mini);
    }

    private static float ClampGcds(long ms, long gcdMs) =>
        ms == long.MaxValue ? 120f : Math.Min(120f, Math.Max(0L, ms) / (float)Math.Max(1L, gcdMs));

    private static float SinceLastBurstGcds(in BurstWindowSnapshot clock, long gcdMs) =>
        clock.SinceBurstStartMs is { } ms ? ms / (float)Math.Max(1L, gcdMs) : -1f;

    private static float UntilNextBurstGcds(in BurstWindowSnapshot clock, long gcdMs) =>
        clock.UntilNextBurstMs >= 999_000L ? 999f : clock.UntilNextBurstMs / (float)Math.Max(1L, gcdMs);
}
