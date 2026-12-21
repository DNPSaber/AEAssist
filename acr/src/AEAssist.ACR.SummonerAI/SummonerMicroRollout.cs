using System.Runtime.InteropServices;
using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Summoner;
using static AEAssist.ACR.SummonerAI.SummonerPolicy;
using static AEAssist4.Jobs.Summoner.SummonerActions;
using static AEAssist4.Jobs.Summoner.SummonerJobFacts;

namespace AEAssist.ACR.SummonerAI;

/// <summary>召唤师终战/停手或长移动微前瞻选定的首步 GCD 动作类型。</summary>
internal enum SummonerMicroAction : byte
{
    None = 0,
    SummonTitan,
    SummonGaruda,
    SummonIfrit,
    TopazGem,
    EmeraldGem,
    RubyGem,
    Slipstream,
    CrimsonCyclone,
    CrimsonStrike,
    RuinIV,
    OutburstFiller,
    RuinFiller,
}

/// <summary>召唤师栈上确定性微前瞻只读状态快照（值类型，52 字节 ≤ 64 字节，零堆分配）。</summary>
[StructLayout(LayoutKind.Sequential)]
internal readonly struct SummonerMiniState
{
    private const byte PrimalTitanBit = 1 << 0;
    private const byte PrimalGarudaBit = 1 << 1;
    private const byte PrimalIfritBit = 1 << 2;

    private const byte FlagCannotHardcast = 1 << 0;
    private const byte FlagSwift = 1 << 1;
    private const byte FlagMoving = 1 << 2;
    private const byte FlagRuinIVReady = 1 << 3;
    private const byte FlagSlipstreamReady = 1 << 4;
    private const byte FlagCrimsonCycloneReady = 1 << 5;
    private const byte FlagCrimsonStrikeReady = 1 << 6;
    private const byte FlagMeleeReachable = 1 << 7;

    private const byte Flag2AoeDisabled = 1 << 0;
    private const byte Flag2BurstDisabled = 1 << 1;
    private const byte Flag2ForecastLosslessInstant = 1 << 2;
    private const byte Flag2HoldLongBurst = 1 << 3;
    private const byte Flag2AoeFillerPreferred = 1 << 6;
    private const byte Flag2EndgameFightEnd = 1 << 7;
    private const byte Flag2HoldCrimsonCycloneWhileMoving = 1 << 4;
    private const byte Flag2CanUseCrimsonCyclone = 1 << 5;

    public readonly int WindowRemainingMs;
    public readonly int FightRemainingMs;
    public readonly int NextDowntimeInMs;
    public readonly int GcdMs;
    public readonly int GcdRemainingMs;
    public readonly int RubyCastMs;
    public readonly int SlipstreamCastMs;
    public readonly int RuinCastMs;
    public readonly int BuffRemainingMs;
    public readonly int FurtherRuinRemainingMs;
    public readonly int AttunementRemainingMs;
    public readonly byte Level;
    public readonly byte Attunement;
    public readonly byte AttunementType;
    public readonly byte Hits5;
    public readonly byte ReadyPrimalMask;
    private readonly byte _flags1;
    private readonly byte _flags2;

    /// <summary>构造栈上微前瞻只读状态。</summary>
    public SummonerMiniState(
        byte level,
        byte attunement,
        SummonerAttunement attunementType,
        byte hits5,
        bool titanReady,
        bool garudaReady,
        bool ifritReady,
        int windowRemainingMs,
        int fightRemainingMs,
        int nextDowntimeInMs,
        int gcdMs,
        int gcdRemainingMs,
        int rubyCastMs,
        int slipstreamCastMs,
        int ruinCastMs,
        int buffRemainingMs,
        int furtherRuinRemainingMs,
        int attunementRemainingMs,
        bool cannotHardcast,
        bool swift,
        bool moving,
        bool ruinIVReady,
        bool slipstreamReady,
        bool crimsonCycloneReady,
        bool crimsonStrikeReady,
        bool meleeReachable,
        bool aoeDisabled,
        bool burstDisabled,
        bool isForecastLosslessInstant,
        bool holdLongBurst,
        bool holdCrimsonCycloneWhileMoving,
        bool canUseCrimsonCyclone,
        bool aoeFillerPreferred,
        bool endgameFightEnd)
    {
        Level = level;
        Attunement = attunement;
        AttunementType = (byte)attunementType;
        Hits5 = hits5;
        ReadyPrimalMask = (byte)(
            (titanReady ? PrimalTitanBit : 0)
            | (garudaReady ? PrimalGarudaBit : 0)
            | (ifritReady ? PrimalIfritBit : 0));
        WindowRemainingMs = Math.Max(0, windowRemainingMs);
        FightRemainingMs = Math.Max(0, fightRemainingMs);
        NextDowntimeInMs = Math.Max(0, nextDowntimeInMs);
        GcdMs = Math.Clamp(gcdMs, 1_500, 3_000);
        GcdRemainingMs = Math.Max(0, gcdRemainingMs);
        RubyCastMs = Math.Max(0, rubyCastMs);
        SlipstreamCastMs = Math.Max(0, slipstreamCastMs);
        RuinCastMs = Math.Max(0, ruinCastMs);
        BuffRemainingMs = Math.Max(0, buffRemainingMs);
        FurtherRuinRemainingMs = Math.Max(0, furtherRuinRemainingMs);
        AttunementRemainingMs = Math.Max(0, attunementRemainingMs);
        _flags1 = (byte)(
            (cannotHardcast ? FlagCannotHardcast : 0)
            | (swift ? FlagSwift : 0)
            | (moving ? FlagMoving : 0)
            | (ruinIVReady ? FlagRuinIVReady : 0)
            | (slipstreamReady ? FlagSlipstreamReady : 0)
            | (crimsonCycloneReady ? FlagCrimsonCycloneReady : 0)
            | (crimsonStrikeReady ? FlagCrimsonStrikeReady : 0)
            | (meleeReachable ? FlagMeleeReachable : 0));
        _flags2 = (byte)(
            (aoeDisabled ? Flag2AoeDisabled : 0)
            | (burstDisabled ? Flag2BurstDisabled : 0)
            | (isForecastLosslessInstant ? Flag2ForecastLosslessInstant : 0)
            | (holdLongBurst ? Flag2HoldLongBurst : 0)
            | (holdCrimsonCycloneWhileMoving ? Flag2HoldCrimsonCycloneWhileMoving : 0)
            | (canUseCrimsonCyclone ? Flag2CanUseCrimsonCyclone : 0)
            | (aoeFillerPreferred ? Flag2AoeFillerPreferred : 0)
            | (endgameFightEnd ? Flag2EndgameFightEnd : 0));
    }

    public bool TitanReady => (ReadyPrimalMask & PrimalTitanBit) != 0;
    public bool GarudaReady => (ReadyPrimalMask & PrimalGarudaBit) != 0;
    public bool IfritReady => (ReadyPrimalMask & PrimalIfritBit) != 0;

    public bool CannotHardcast => (_flags1 & FlagCannotHardcast) != 0;
    public bool Swift => (_flags1 & FlagSwift) != 0;
    public bool Moving => (_flags1 & FlagMoving) != 0;
    public bool RuinIVReady => (_flags1 & FlagRuinIVReady) != 0;
    public bool SlipstreamReady => (_flags1 & FlagSlipstreamReady) != 0;
    public bool CrimsonCycloneReady => (_flags1 & FlagCrimsonCycloneReady) != 0;
    public bool CrimsonStrikeReady => (_flags1 & FlagCrimsonStrikeReady) != 0;
    public bool MeleeReachable => (_flags1 & FlagMeleeReachable) != 0;

    public bool AoeDisabled => (_flags2 & Flag2AoeDisabled) != 0;
    public bool BurstDisabled => (_flags2 & Flag2BurstDisabled) != 0;
    public bool IsForecastLosslessInstant => (_flags2 & Flag2ForecastLosslessInstant) != 0;
    public bool HoldLongBurst => (_flags2 & Flag2HoldLongBurst) != 0;
    public bool HoldCrimsonCycloneWhileMoving => (_flags2 & Flag2HoldCrimsonCycloneWhileMoving) != 0;
    public bool CanUseCrimsonCyclone => (_flags2 & Flag2CanUseCrimsonCyclone) != 0;
    public bool AoeFillerPreferred => (_flags2 & Flag2AoeFillerPreferred) != 0;
    public bool EndgameFightEnd => (_flags2 & Flag2EndgameFightEnd) != 0;
}

/// <summary>召唤师栈上零分配确定性微前瞻与终战/停手多步搜索工具。</summary>
internal static class SummonerMicroRollout
{
    private const int CastSafetyMarginMs = 150;
    private const int MaxRolloutDepth = 6;
    private const int MaxRolloutNodes = 64;

    private struct SearchState
    {
        public int RemainingMs;
        public int BuffRemainingMs;
        public int RubyRecastLeftMs;
        public byte Attunement;
        public byte AttunementType;
        public byte ReadyMask;
        public bool RuinIVReady;
        public bool SlipstreamReady;
        public bool CrimsonCycloneReady;
        public bool CrimsonStrikeReady;
        public bool SwiftAvailable;
    }

    /// <summary>从当前帧只读上下文采集栈上微前瞻状态（零堆分配）。</summary>
    public static SummonerMiniState FromContext(in SummonerContext ctx)
    {
        var gcdMs = Math.Clamp(ClampMs(ctx.Frame.ExecutionWindow.GcdDurationMs ?? NormalRecastMs), 1_500, 3_000);
        var gcdRemainingMs = ctx.Forecast ? ClampMs(ctx.Frame.ExecutionWindow.GcdRemainingMs ?? 0) : 0;
        var rawWindow = Math.Min(ctx.FightRemainingMs, ctx.NextDowntimeInMs);
        var windowRemainingMs = ClampMs(rawWindow);
        var rubyCastMs = ClampMs(FrameQuery.Action(ctx.Frame, RubyRite.Key)?.CastTimeMs ?? RubyCastMs);
        var slipstreamCastMs = ClampMs(FrameQuery.Action(ctx.Frame, Slipstream.Key)?.CastTimeMs ?? SlipstreamCastMs);
        var ruinCastMs = ClampMs(FrameQuery.Action(ctx.Frame, Ruin.Key)?.CastTimeMs ?? NormalCastMs);

        var searingLeft = Remaining(ctx.Frame, SearingLightStatus);
        var raidBuffLeft = ctx.HasTarget ? ctx.Policy.GetRaidBuffRemainingMs(ctx.Frame, ctx.Target.ObjectId) : 0L;
        var buffLeft = Math.Max(Math.Max(searingLeft, raidBuffLeft), ctx.MedicatedRemainingMs);
        var furtherRuinLeft = Remaining(ctx.Frame, FurtherRuinStatus);

        var titanReady = ctx.Gauge.IsTitanReady
            && TryReadyResolvedAny(ctx.Frame, SummonTopaz, ctx.NativeTarget, ctx.Forecast, out _);
        var garudaReady = ctx.Gauge.IsGarudaReady
            && TryReadyResolvedAny(ctx.Frame, SummonEmerald, ctx.NativeTarget, ctx.Forecast, out _);
        var ifritReady = ctx.Gauge.IsIfritReady
            && TryReadyResolvedAny(ctx.Frame, SummonRuby, ctx.NativeTarget, ctx.Forecast, out _);

        var ruinIVReady = ctx.HasTarget && Ready(ctx.Frame, RuinIV, ctx.NativeTarget, ctx.Forecast);
        var slipstreamReady = ctx.HasTarget
            && !ctx.HoldDungeonBurst
            && Ready(ctx.Frame, Slipstream, ctx.NativeTarget, ctx.Forecast);
        var crimsonCycloneReady = ctx.HasTarget
            && SummonerGcdRules.CanUseCrimsonCyclone(ctx.Frame, ctx.Target, ctx.Gauge, ctx.NativeTarget, ctx.Forecast, ctx.Moving, ctx.CallbackContext);
        var crimsonStrikeReady = ctx.CanSpendCrimsonStrikeNow;
        var meleeReachable = ctx.HasTarget && CanReachMelee(ctx.Frame, ctx.Target);

        var hits5 = (byte)Math.Clamp(ctx.Hits5, 0, byte.MaxValue);
        var aoeFillerPreferred = hits5 >= (ctx.Level is >= RuinIIILevel and < TriDisasterLevel or >= EnhancedPotencyLevel ? 4 : 3);
        var endgameFightEnd = ctx.FightRemainingMs <= ctx.NextDowntimeInMs;
        var holdCycloneWhileMoving = SettingQuery.ReadBoolOrDefault(
            ctx.CallbackContext, SummonerSettings.HoldCrimsonCycloneWhileMoving, true);

        return new SummonerMiniState(
            level: ctx.Level,
            attunement: ctx.Gauge.Attunement,
            attunementType: ctx.Gauge.AttunementType,
            hits5: hits5,
            titanReady: titanReady,
            garudaReady: garudaReady,
            ifritReady: ifritReady,
            windowRemainingMs: windowRemainingMs,
            fightRemainingMs: ClampMs(ctx.FightRemainingMs),
            nextDowntimeInMs: ClampMs(ctx.NextDowntimeInMs),
            gcdMs: gcdMs,
            gcdRemainingMs: gcdRemainingMs,
            rubyCastMs: rubyCastMs,
            slipstreamCastMs: slipstreamCastMs,
            ruinCastMs: ruinCastMs,
            buffRemainingMs: ClampMs(buffLeft),
            furtherRuinRemainingMs: ClampMs(furtherRuinLeft),
            attunementRemainingMs: ClampMs(ctx.Gauge.AttunementRemainingMs),
            cannotHardcast: ctx.CannotHardcast,
            swift: ctx.Swift,
            moving: ctx.Moving,
            ruinIVReady: ruinIVReady,
            slipstreamReady: slipstreamReady,
            crimsonCycloneReady: crimsonCycloneReady,
            crimsonStrikeReady: crimsonStrikeReady,
            meleeReachable: meleeReachable,
            aoeDisabled: ctx.Frame.AoeDisabled,
            burstDisabled: ctx.Frame.BurstDisabled,
            isForecastLosslessInstant: ctx.IsForecastLosslessInstant,
            holdLongBurst: ctx.HoldLongBurst,
            holdCrimsonCycloneWhileMoving: holdCycloneWhileMoving,
            canUseCrimsonCyclone: ctx.CanUseIfritDashSafely,
            aoeFillerPreferred: aoeFillerPreferred,
            endgameFightEnd: endgameFightEnd);
    }

    /// <summary>
    /// 在终战或停手前 <c>&lt;= EndgameSearchMaxGcds * GcdMs</c> 窗内执行栈上确定性微搜索，
    /// 规避无法读完的长咏唱并在剩余 GCD 有限时选出总威力最高的首步 GCD 动作。
    /// </summary>
    public static bool TryPickEndgameAction(in SummonerMiniState state, out SummonerMicroAction action)
    {
        action = SummonerMicroAction.None;
        if (state.WindowRemainingMs >= int.MaxValue)
            return false;

        var effectiveRemainingMs = state.WindowRemainingMs - state.GcdRemainingMs;
        if (effectiveRemainingMs <= 0)
            return false;

        var maxHorizonMs = (long)Math.Round(Math.Clamp(SummonerTuning.Active.EndgameSearchMaxGcds, 2.0, 8.0) * state.GcdMs);
        if (effectiveRemainingMs > maxHorizonMs)
            return false;

        // 常规剩余属性以太（泰坦/迦楼罗）在窗口充足时交由既定宝石优先级处理；
        // 在无以太、火神无法读完 Ruby Rite、风神螺旋气流临期折算、或终战最后 1–2 GCD 允许 800p 蛮神覆写时介入微搜索。
        if (state.Attunement > 0)
        {
            var attuneKind = (SummonerAttunement)state.AttunementType;
            var ifritBlocked = attuneKind == SummonerAttunement.Ifrit
                && !state.CrimsonCycloneReady
                && !state.CrimsonStrikeReady
                && !CanCompleteCast(in state, state.Swift, state.RubyCastMs, effectiveRemainingMs);
            var garudaSlipstreamEval = attuneKind == SummonerAttunement.Garuda
                && state.SlipstreamReady
                && (!CanCompleteCast(in state, state.Swift, state.SlipstreamCastMs, effectiveRemainingMs)
                    || effectiveRemainingMs <= 12_000);
            var lastGcdOverwriteEligible = state.EndgameFightEnd
                && !state.HoldLongBurst
                && state.ReadyPrimalMask != 0
                && effectiveRemainingMs <= 2 * state.GcdMs + 200;
            if (!ifritBlocked && !garudaSlipstreamEval && !lastGcdOverwriteEligible)
                return false;
        }

        // 停机前若毁绝即将在停机/后续亚灵神期间过期（<= 25s），交由 RuinIV 倾泻规则抢救。
        if (!state.EndgameFightEnd && state.RuinIVReady && state.FurtherRuinRemainingMs is > 0 and <= 25_000)
            return false;

        var initial = new SearchState
        {
            RemainingMs = effectiveRemainingMs,
            BuffRemainingMs = Math.Max(0, state.BuffRemainingMs - state.GcdRemainingMs),
            RubyRecastLeftMs = 0,
            Attunement = state.Attunement,
            AttunementType = state.AttunementType,
            ReadyMask = state.ReadyPrimalMask,
            RuinIVReady = state.RuinIVReady,
            SlipstreamReady = state.SlipstreamReady,
            CrimsonCycloneReady = state.CrimsonCycloneReady,
            CrimsonStrikeReady = state.CrimsonStrikeReady,
            SwiftAvailable = state.Swift,
        };

        var nodes = 0;
        var bestScore = Search(in state, initial, depth: 0, ref nodes, out action);
        return bestScore > 0.0 && action != SummonerMicroAction.None;
    }

    /// <summary>判断在团辅尾窗或低威力宝石耀阶段是否应优先抢出高威瞬发毁绝（520 威力）。</summary>
    public static bool ShouldPrioritizeRuinIVInBuff(in SummonerContext ctx)
    {
        var mode = SummonerTuning.Active.Ruin4InBuffPriorityMode;
        if (mode < 0.5 || ctx.SearingPending)
            return false;

        if (!Ready(ctx.Frame, RuinIV, ctx.NativeTarget, ctx.Forecast))
            return false;

        var searingLeft = Remaining(ctx.Frame, SearingLightStatus);
        var raidBuffLeft = ctx.Policy.GetRaidBuffRemainingMs(ctx.Frame, ctx.Target.ObjectId);
        var medicatedUrgent = ctx.MedicatedRemainingMs is > 0 and <= 3_000 ? ctx.MedicatedRemainingMs : 0L;
        var buffLeft = Math.Max(Math.Max(searingLeft, raidBuffLeft), medicatedUrgent);
        if (buffLeft <= 0)
            return false;

        // 团辅已进入末尾 2 个 GCD 内，优先用 520 威力瞬发毁绝替换较低威力的宝石耀。
        var imminentBuffEnd = buffLeft <= 6_000;
        if (mode < 1.5 && !imminentBuffEnd && ctx.Gauge.AttunementType != SummonerAttunement.Garuda)
            return false;

        if (ctx.Hits5 >= 3)
            return ctx.Gauge.AttunementType is SummonerAttunement.Titan or SummonerAttunement.Garuda;

        return ctx.Level >= RiteLevel
            && ctx.Gauge.Attunement > 0
            && ctx.Gauge.AttunementType is SummonerAttunement.Titan or SummonerAttunement.Garuda;
    }

    private static double Search(
        in SummonerMiniState state,
        SearchState cur,
        int depth,
        ref int nodes,
        out SummonerMicroAction bestAction)
    {
        bestAction = SummonerMicroAction.None;
        if (cur.RemainingMs <= 0 || depth >= MaxRolloutDepth || nodes >= MaxRolloutNodes)
            return 0.0;

        nodes++;
        var bestPotency = 0.0;

        // 1. 蛮神奥义：深红强袭 / 深红旋风 / 螺旋气流
        if (cur.CrimsonStrikeReady)
        {
            var p = EvalStep(in state, cur, SummonerMicroAction.CrimsonStrike, depth, ref nodes);
            if (p > bestPotency)
            {
                bestPotency = p;
                bestAction = SummonerMicroAction.CrimsonStrike;
            }
        }

        if (cur.CrimsonCycloneReady)
        {
            var p = EvalStep(in state, cur, SummonerMicroAction.CrimsonCyclone, depth, ref nodes);
            if (p > bestPotency)
            {
                bestPotency = p;
                bestAction = SummonerMicroAction.CrimsonCyclone;
            }
        }

        if (cur.SlipstreamReady && CanCompleteCast(in state, cur.SwiftAvailable, state.SlipstreamCastMs, cur.RemainingMs))
        {
            var p = EvalStep(in state, cur, SummonerMicroAction.Slipstream, depth, ref nodes);
            if (p > bestPotency)
            {
                bestPotency = p;
                bestAction = SummonerMicroAction.Slipstream;
            }
        }

        // 2. 当前属性以太宝石耀（注意 Ifrit 需检查 2.8s 读条能否在残余时间窗内完成）
        if (cur.Attunement > 0)
        {
            var gemAction = (SummonerAttunement)cur.AttunementType switch
            {
                SummonerAttunement.Titan => SummonerMicroAction.TopazGem,
                SummonerAttunement.Garuda => SummonerMicroAction.EmeraldGem,
                SummonerAttunement.Ifrit when CanCompleteCast(in state, cur.SwiftAvailable, state.RubyCastMs, cur.RemainingMs) => SummonerMicroAction.RubyGem,
                _ => SummonerMicroAction.None,
            };

            if (gemAction != SummonerMicroAction.None)
            {
                var p = EvalStep(in state, cur, gemAction, depth, ref nodes);
                if (p > bestPotency)
                {
                    bestPotency = p;
                    bestAction = gemAction;
                }
            }
        }

        // 3. 召唤三蛮神（常规需 Attunement == 0；仅在确定终战最后 1 GCD 时允许高威 800 蛮神收尾）
        var allowLastGcdOverwrite = state.EndgameFightEnd && !state.HoldLongBurst && cur.RemainingMs <= state.GcdMs + 100;
        if ((cur.Attunement == 0 || allowLastGcdOverwrite) && !state.HoldLongBurst)
        {
            if ((cur.ReadyMask & 1) != 0)
            {
                var p = EvalStep(in state, cur, SummonerMicroAction.SummonTitan, depth, ref nodes);
                if (p > bestPotency)
                {
                    bestPotency = p;
                    bestAction = SummonerMicroAction.SummonTitan;
                }
            }

            if ((cur.ReadyMask & 2) != 0)
            {
                var p = EvalStep(in state, cur, SummonerMicroAction.SummonGaruda, depth, ref nodes);
                if (p > bestPotency)
                {
                    bestPotency = p;
                    bestAction = SummonerMicroAction.SummonGaruda;
                }
            }

            if ((cur.ReadyMask & 4) != 0)
            {
                var p = EvalStep(in state, cur, SummonerMicroAction.SummonIfrit, depth, ref nodes);
                if (p > bestPotency)
                {
                    bestPotency = p;
                    bestAction = SummonerMicroAction.SummonIfrit;
                }
            }
        }

        // 4. 瞬发毁绝（520 威力）
        if (cur.RuinIVReady)
        {
            var p = EvalStep(in state, cur, SummonerMicroAction.RuinIV, depth, ref nodes);
            if (p > bestPotency)
            {
                bestPotency = p;
                bestAction = SummonerMicroAction.RuinIV;
            }
        }

        // 5. 基础填充（仅在能完整读条时纳入候选）
        if (CanCompleteCast(in state, cur.SwiftAvailable, state.RuinCastMs, cur.RemainingMs))
        {
            var filler = state.AoeFillerPreferred ? SummonerMicroAction.OutburstFiller : SummonerMicroAction.RuinFiller;
            var p = EvalStep(in state, cur, filler, depth, ref nodes);
            if (p > bestPotency)
            {
                bestPotency = p;
                bestAction = filler;
            }
        }

        return bestPotency;
    }

    private static double EvalStep(
        in SummonerMiniState state,
        SearchState cur,
        SummonerMicroAction action,
        int depth,
        ref int nodes)
    {
        var next = cur;
        double immediate;
        int castMs;
        int recastMs;

        switch (action)
        {
            case SummonerMicroAction.SummonTitan:
                immediate = PrimalSummonPotency(state.Level, state.Hits5, SummonerAttunement.Titan);
                castMs = 0;
                recastMs = state.GcdMs;
                next.ReadyMask &= unchecked((byte)~1);
                next.Attunement = TitanAttunementCap;
                next.AttunementType = (byte)SummonerAttunement.Titan;
                next.SlipstreamReady = false;
                next.CrimsonCycloneReady = false;
                next.CrimsonStrikeReady = false;
                break;

            case SummonerMicroAction.SummonGaruda:
                immediate = PrimalSummonPotency(state.Level, state.Hits5, SummonerAttunement.Garuda);
                castMs = 0;
                recastMs = state.GcdMs;
                next.ReadyMask &= unchecked((byte)~2);
                next.Attunement = GarudaAttunementCap;
                next.AttunementType = (byte)SummonerAttunement.Garuda;
                next.SlipstreamReady = state.Level >= ElementalMasteryLevel;
                next.CrimsonCycloneReady = false;
                next.CrimsonStrikeReady = false;
                break;

            case SummonerMicroAction.SummonIfrit:
                immediate = PrimalSummonPotency(state.Level, state.Hits5, SummonerAttunement.Ifrit);
                castMs = 0;
                recastMs = state.GcdMs;
                next.ReadyMask &= unchecked((byte)~4);
                next.Attunement = IfritAttunementCap;
                next.AttunementType = (byte)SummonerAttunement.Ifrit;
                next.SlipstreamReady = false;
                next.CrimsonCycloneReady = state.Level >= ElementalMasteryLevel
                    && state.CanUseCrimsonCyclone
                    && (!state.Moving || !state.HoldCrimsonCycloneWhileMoving);
                next.CrimsonStrikeReady = false;
                break;

            case SummonerMicroAction.TopazGem:
                immediate = TopazGemPotency(state.Level, state.Hits5);
                castMs = 0;
                recastMs = state.GcdMs;
                next.Attunement = (byte)Math.Max(0, next.Attunement - 1);
                if (next.Attunement == 0)
                    next.AttunementType = 0;
                break;

            case SummonerMicroAction.EmeraldGem:
                immediate = EmeraldGemPotency(state.Level, state.Hits5);
                castMs = 0;
                recastMs = EmeraldRecastMs;
                next.Attunement = (byte)Math.Max(0, next.Attunement - 1);
                if (next.Attunement == 0)
                    next.AttunementType = 0;
                break;

            case SummonerMicroAction.RubyGem:
                immediate = RubyGemPotency(state.Level, state.Hits5);
                castMs = next.SwiftAvailable ? 0 : state.RubyCastMs;
                recastMs = RubyRecastMs;
                next.SwiftAvailable = false;
                next.Attunement = (byte)Math.Max(0, next.Attunement - 1);
                if (next.Attunement == 0)
                    next.AttunementType = 0;
                break;

            case SummonerMicroAction.Slipstream:
                immediate = SlipstreamPotency(state.Level, state.Hits5, cur.RemainingMs - (next.SwiftAvailable ? 0 : state.SlipstreamCastMs));
                castMs = next.SwiftAvailable ? 0 : state.SlipstreamCastMs;
                recastMs = SlipstreamRecastMs;
                next.SwiftAvailable = false;
                next.SlipstreamReady = false;
                break;

            case SummonerMicroAction.CrimsonCyclone:
                immediate = CrimsonPotency(state.Level, state.Hits5);
                castMs = 0;
                recastMs = state.GcdMs;
                next.CrimsonCycloneReady = false;
                next.CrimsonStrikeReady = state.MeleeReachable;
                break;

            case SummonerMicroAction.CrimsonStrike:
                immediate = CrimsonPotency(state.Level, state.Hits5);
                castMs = 0;
                recastMs = state.GcdMs;
                next.CrimsonStrikeReady = false;
                break;

            case SummonerMicroAction.RuinIV:
                immediate = RuinIVPotency(state.Level, state.Hits5);
                castMs = 0;
                recastMs = state.GcdMs;
                next.RuinIVReady = false;
                break;

            case SummonerMicroAction.OutburstFiller:
                immediate = OutburstPotency(state.Level, state.Hits5);
                castMs = next.SwiftAvailable ? 0 : state.RuinCastMs;
                recastMs = state.GcdMs;
                next.SwiftAvailable = false;
                break;

            case SummonerMicroAction.RuinFiller:
                immediate = RuinPotency(state.Level);
                castMs = next.SwiftAvailable ? 0 : state.RuinCastMs;
                recastMs = state.GcdMs;
                next.SwiftAvailable = false;
                break;

            default:
                return 0.0;
        }

        if (castMs > 0 && cur.RemainingMs <= castMs + CastSafetyMarginMs)
            return 0.0;

        if (cur.BuffRemainingMs > castMs + 100)
            immediate *= 1.08;

        next.RemainingMs = cur.RemainingMs - recastMs;
        next.BuffRemainingMs = Math.Max(0, cur.BuffRemainingMs - recastMs);
        if (next.RemainingMs <= 0)
            return immediate;

        return immediate + Search(in state, next, depth + 1, ref nodes, out _);
    }

    private static bool CanCompleteCast(in SummonerMiniState state, bool swiftAvailable, int castMs, int remainingMs)
    {
        if (castMs <= 0 || swiftAvailable)
            return true;
        if (state.IsForecastLosslessInstant || state.CannotHardcast)
            return false;
        return remainingMs > castMs + CastSafetyMarginMs;
    }

    private static double PrimalSummonPotency(byte level, byte hits5, SummonerAttunement kind)
    {
        var single = level >= SummonIILevel
            ? (level >= EnhancedPotencyLevel ? 800.0 : 750.0)
            : kind switch
            {
                SummonerAttunement.Ifrit => level >= EnkindleGemLevel ? 600.0 : (level >= SummonIfritLevel ? 500.0 : 400.0),
                SummonerAttunement.Titan => level >= EnkindleGemLevel ? 600.0 : (level >= SummonTitanLevel ? 500.0 : 400.0),
                SummonerAttunement.Garuda => level >= EnkindleGemLevel ? 600.0 : (level >= SummonGarudaLevel ? 100.0 : 400.0),
                _ => 400.0,
            };
        var extra = hits5 > 1 && level >= EnkindleGemLevel ? (hits5 - 1) * single * 0.50 : 0.0;
        return single + extra;
    }

    private static double TopazGemPotency(byte level, byte hits5)
    {
        var mb = level >= ElementalMasteryLevel
            ? (level >= EnhancedPotencyLevel ? 160.0 : 150.0) * (1.0 + Math.Max(0, hits5 - 1) * 0.40)
            : 0.0;
        if (hits5 >= 3 && level >= OutburstLevel)
        {
            var aoe = level >= CatastropheLevel ? 140.0 : level >= TriDisasterLevel ? 130.0 : 110.0;
            return aoe * hits5 + mb;
        }

        var st = level >= RiteLevel
            ? (level >= EnhancedPotencyLevel ? 340.0 : level >= EnhancedGemLevel ? 330.0 : 320.0)
            : level >= RuinIIILevel ? 300.0 : level >= RuinIILevel ? 270.0 : 240.0;
        return st + mb;
    }

    private static double EmeraldGemPotency(byte level, byte hits5)
    {
        var aoeThreshold = level is >= RiteLevel and < TriDisasterLevel ? 4 : 3;
        if (hits5 >= aoeThreshold && level >= OutburstLevel)
        {
            var aoe = level >= CatastropheLevel ? 100.0 : level >= TriDisasterLevel ? 90.0 : 70.0;
            return aoe * hits5;
        }

        return level >= RiteLevel
            ? (level >= EnhancedPotencyLevel ? 280.0 : level >= EnhancedGemLevel ? 230.0 : 220.0)
            : level >= RuinIIILevel ? 180.0 : level >= RuinIILevel ? 170.0 : 160.0;
    }

    private static double RubyGemPotency(byte level, byte hits5)
    {
        if (hits5 >= 3 && level >= OutburstLevel)
        {
            var aoe = level >= CatastropheLevel ? 210.0 : level >= TriDisasterLevel ? 190.0 : 160.0;
            return aoe * hits5;
        }

        return level >= RiteLevel
            ? (level >= EnhancedPotencyLevel ? 620.0 : level >= EnhancedGemLevel ? 510.0 : 480.0)
            : level >= RuinIIILevel ? 410.0 : level >= RuinIILevel ? 380.0 : 340.0;
    }

    private static double SlipstreamPotency(byte level, byte hits5, int activeMsAfterCast)
    {
        var single = level >= EnhancedPotencyLevel ? 520.0 : 430.0;
        var direct = single * (1.0 + Math.Max(0, hits5 - 1) * 0.40);
        var ticks = Math.Clamp(activeMsAfterCast / 3_000, 0, 5);
        return direct + ticks * 30.0;
    }

    private static double CrimsonPotency(byte level, byte hits5)
    {
        var single = level >= EnhancedPotencyLevel ? 560.0 : 430.0;
        return single * (1.0 + Math.Max(0, hits5 - 1) * 0.40);
    }

    private static double RuinIVPotency(byte level, byte hits5)
    {
        var single = level >= EnhancedPotencyLevel ? 520.0 : 430.0;
        return single * (1.0 + Math.Max(0, hits5 - 1) * 0.40);
    }

    private static double OutburstPotency(byte level, byte hits5)
    {
        var single = level >= TriDisasterLevel ? 120.0 : 100.0;
        return single * Math.Max(1, (int)hits5);
    }

    private static double RuinPotency(byte level) =>
        level >= EnhancedPotencyLevel ? 400.0
        : level >= EnhancedGemLevel ? 310.0
        : level >= RuinIIILevel ? 300.0
        : level >= RuinIILevel ? 270.0
        : 240.0;

    private static int ClampMs(long value) =>
        value <= 0 ? 0 : value >= int.MaxValue ? int.MaxValue : (int)value;
}
