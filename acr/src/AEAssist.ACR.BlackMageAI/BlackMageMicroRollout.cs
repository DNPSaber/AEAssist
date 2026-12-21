using System.Runtime.InteropServices;
using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.BlackMage.BlackMageActions;
using static AEAssist4.Jobs.BlackMage.BlackMageJobFacts;

namespace AEAssist.ACR.BlackMageAI;

/// <summary>黑魔法师终战/停手微搜索选定的最优首步 GCD 动作类型。</summary>
internal enum BlackMageEndgameAction : byte
{
    None = 0,
    FireIV,
    Flare,
    FlareStar,
    Despair,
    FireIII,
    Fire,
    Paradox,
    Xenoglossy,
    Foul,
    HighThunder,
    BlizzardIII,
    BlizzardIV,
    TransposeToIceForParadox,
    TransposeToFireForFireIII,
}

/// <summary>黑魔法师第 2 层栈上确定性微前瞻只读状态快照（值类型，56 字节 ≤ 64 字节，零堆分配）。</summary>
[StructLayout(LayoutKind.Sequential)]
internal readonly struct BlackMageMiniState
{
    private const byte FlagParadox = 1 << 0;
    private const byte FlagFirestarter = 1 << 1;
    private const byte FlagThunderhead = 1 << 2;
    private const byte FlagManafontReady = 1 << 3;
    private const byte FlagCannotHardcast = 1 << 4;
    private const byte FlagInstantReady = 1 << 5;
    private const byte FlagSuppressFinishers = 1 << 6;
    private const byte FlagAoeOrCleave = 1 << 7;

    private const byte Flag2SwiftcastReady = 1 << 0;
    private const byte Flag2TransposeReady = 1 << 1;
    private const byte Flag2DotBlacklisted = 1 << 2;
    private const byte Flag2SkipDot = 1 << 3;
    private const byte Flag2EnochianOvercapSoon = 1 << 4;
    private const byte Flag2ForecastLosslessInstant = 1 << 5;
    private const byte Flag2MidFightDowntime = 1 << 6;
    private const byte Flag2PolyDumpDowntime = 1 << 7;

    public readonly long WindowRemainingMs;
    public readonly uint Mp;
    public readonly int GcdMs;
    public readonly int FireIVCastMs;
    public readonly int FlareCastMs;
    public readonly int FlareStarCastMs;
    public readonly ushort BlizzardIIICastMs;
    public readonly ushort BlizzardIVCastMs;
    public readonly ushort DotRemainingMs;
    public readonly ushort RaidBuffRemainingMs;
    public readonly ushort RaidBuffExpectedInMs;
    public readonly byte Level;
    public readonly byte UmbralHearts;
    public readonly byte AstralSoulStacks;
    public readonly byte AstralFireStacks;
    public readonly byte UmbralIceStacks;
    public readonly byte PolyglotStacks;
    public readonly byte ActiveInstantStacks;
    public readonly byte TriplecastCharges;
    public readonly bool AoeDisabled;
    private readonly byte _flags;
    private readonly byte _flags2;

    /// <summary>构造栈上微前瞻只读状态。</summary>
    public BlackMageMiniState(
        byte level,
        uint mp,
        byte umbralHearts,
        byte astralSoulStacks,
        byte astralFireStacks,
        byte umbralIceStacks,
        bool hasParadox,
        bool hasFirestarter,
        bool hasThunderhead,
        byte polyglotStacks,
        bool manafontReady,
        int gcdMs,
        long windowRemainingMs,
        int fireIVCastMs,
        int flareCastMs,
        int flareStarCastMs,
        bool cannotHardcast = false,
        bool instantReady = false,
        bool suppressFinishers = false,
        int blizzardIIICastMs = 3_500,
        int blizzardIVCastMs = 2_000,
        long dotRemainingMs = 0,
        long raidBuffRemainingMs = 0,
        long? raidBuffExpectedInMs = null,
        byte activeInstantStacks = 0,
        byte triplecastCharges = 0,
        bool swiftcastReady = false,
        bool transposeReady = false,
        bool aoeOrCleave = false,
        bool dotBlacklisted = false,
        bool skipDot = false,
        bool enochianOvercapSoon = false,
        bool isForecastLosslessInstant = false,
        bool isMidFightDowntime = false,
        bool polyDumpDowntime = false,
        bool aoeDisabled = false)
    {
        Level = level;
        Mp = mp;
        UmbralHearts = umbralHearts;
        AstralSoulStacks = astralSoulStacks;
        AstralFireStacks = astralFireStacks;
        UmbralIceStacks = umbralIceStacks;
        PolyglotStacks = polyglotStacks;
        GcdMs = Math.Clamp(gcdMs, 1_500, 3_000);
        WindowRemainingMs = windowRemainingMs;
        FireIVCastMs = Math.Max(0, fireIVCastMs);
        FlareCastMs = Math.Max(0, flareCastMs);
        FlareStarCastMs = Math.Max(0, flareStarCastMs);
        BlizzardIIICastMs = (ushort)Math.Clamp(blizzardIIICastMs, 0, ushort.MaxValue);
        BlizzardIVCastMs = (ushort)Math.Clamp(blizzardIVCastMs, 0, ushort.MaxValue);
        DotRemainingMs = (ushort)Math.Clamp(dotRemainingMs, 0L, ushort.MaxValue);
        RaidBuffRemainingMs = (ushort)Math.Clamp(raidBuffRemainingMs, 0L, ushort.MaxValue);
        RaidBuffExpectedInMs = raidBuffExpectedInMs is { } exp and >= 0
            ? (ushort)Math.Clamp(exp, 0L, ushort.MaxValue)
            : ushort.MaxValue;
        ActiveInstantStacks = activeInstantStacks;
        TriplecastCharges = triplecastCharges;
        AoeDisabled = aoeDisabled;
        _flags = (byte)(
            (hasParadox ? FlagParadox : 0)
            | (hasFirestarter ? FlagFirestarter : 0)
            | (hasThunderhead ? FlagThunderhead : 0)
            | (manafontReady ? FlagManafontReady : 0)
            | (cannotHardcast ? FlagCannotHardcast : 0)
            | (instantReady ? FlagInstantReady : 0)
            | (suppressFinishers ? FlagSuppressFinishers : 0)
            | (aoeOrCleave ? FlagAoeOrCleave : 0));
        _flags2 = (byte)(
            (swiftcastReady ? Flag2SwiftcastReady : 0)
            | (transposeReady ? Flag2TransposeReady : 0)
            | (dotBlacklisted ? Flag2DotBlacklisted : 0)
            | (skipDot ? Flag2SkipDot : 0)
            | (enochianOvercapSoon ? Flag2EnochianOvercapSoon : 0)
            | (isForecastLosslessInstant ? Flag2ForecastLosslessInstant : 0)
            | (isMidFightDowntime ? Flag2MidFightDowntime : 0)
            | (polyDumpDowntime ? Flag2PolyDumpDowntime : 0));
    }

    public bool HasParadox => (_flags & FlagParadox) != 0;
    public bool HasFirestarter => (_flags & FlagFirestarter) != 0;
    public bool HasThunderhead => (_flags & FlagThunderhead) != 0;
    public bool ManafontReady => (_flags & FlagManafontReady) != 0;
    public bool CannotHardcast => (_flags & FlagCannotHardcast) != 0;
    public bool InstantReady => (_flags & FlagInstantReady) != 0;
    public bool SuppressFinishers => (_flags & FlagSuppressFinishers) != 0;
    public bool AoeOrCleave => (_flags & FlagAoeOrCleave) != 0;

    public bool SwiftcastReady => (_flags2 & Flag2SwiftcastReady) != 0;
    public bool TransposeReady => (_flags2 & Flag2TransposeReady) != 0;
    public bool DotBlacklisted => (_flags2 & Flag2DotBlacklisted) != 0;
    public bool SkipDot => (_flags2 & Flag2SkipDot) != 0;
    public bool EnochianOvercapSoon => (_flags2 & Flag2EnochianOvercapSoon) != 0;
    public bool IsForecastLosslessInstant => (_flags2 & Flag2ForecastLosslessInstant) != 0;
    public bool IsMidFightDowntime => (_flags2 & Flag2MidFightDowntime) != 0;
    public bool PolyDumpDowntime => (_flags2 & Flag2PolyDumpDowntime) != 0;

    /// <summary>当前灵极心状态下下一发炽炎所需的魔力消耗。</summary>
    public uint NextFireIVCost => UmbralHearts > 0 ? FireIVMpCost : FireIVMpCost * 2;
}

/// <summary>黑魔法师第 2 层（含 Layer 2++）栈上零分配确定性微前瞻、终战微搜索与非标/短火对齐工具。</summary>
internal static class BlackMageMicroRollout
{
    private const int DefaultSpellCastMs = 2_000;
    private const int MaxRolloutSteps = 5;
    private const int MaxEndgameSteps = 6;
    private const double RaidBuffMultiplier = 1.20;

    // 7.58 星极火 III 真实元素折算期望威力（去掉天语公共乘子）：火IV=540 (300*1.8)、核爆=432 (240*1.8)、耀星=900 (500*1.8)、悖论=540 (无属性 1.0)、绝望=630 (350*1.8)。
    private const int FirePotencyAf3 = 324;
    private const int FireIVPotency = 540;
    private const int FlarePotency = 432;
    private const int FlareStarPotency = 900;
    private const int ParadoxPotency = 540;
    private const int DespairPotency = 630;
    private const int XenoglossyPotency = 890;
    private const int FoulPotency = 600;
    private const int BlizzardIIIBasePotency = 290;
    private const int BlizzardIVPotency = 300;
    private const int FireIIIBasePotency = 290;
    private const int HighThunderDirectPotency = 150;
    private const int HighThunderTickPotency = 60;

    private const uint FlareWithHeartsMpCost = 5_867;

    private readonly struct EndgameNode
    {
        public readonly long ElapsedMs;
        public readonly long TransposeReadyAtMs;
        public readonly uint Mp;
        public readonly ushort DotRemainingMs;
        public readonly byte Af;
        public readonly byte Ui;
        public readonly byte Uh;
        public readonly byte Soul;
        public readonly byte Poly;
        public readonly byte ActiveInstants;
        public readonly byte FreeSwift;
        public readonly byte FreeTriple;
        public readonly byte Flags;

        private const byte NodeParadox = 1 << 0;
        private const byte NodeFirestarter = 1 << 1;
        private const byte NodeThunderhead = 1 << 2;
        private const byte NodeManafontReady = 1 << 3;

        public EndgameNode(
            long elapsedMs,
            long transposeReadyAtMs,
            uint mp,
            ushort dotRemainingMs,
            byte af,
            byte ui,
            byte uh,
            byte soul,
            byte poly,
            byte activeInstants,
            byte freeSwift,
            byte freeTriple,
            bool hasParadox,
            bool hasFirestarter,
            bool hasThunderhead,
            bool manafontReady)
        {
            ElapsedMs = elapsedMs;
            TransposeReadyAtMs = transposeReadyAtMs;
            Mp = mp;
            DotRemainingMs = dotRemainingMs;
            Af = af;
            Ui = ui;
            Uh = uh;
            Soul = soul;
            Poly = poly;
            ActiveInstants = activeInstants;
            FreeSwift = freeSwift;
            FreeTriple = freeTriple;
            Flags = (byte)(
                (hasParadox ? NodeParadox : 0)
                | (hasFirestarter ? NodeFirestarter : 0)
                | (hasThunderhead ? NodeThunderhead : 0)
                | (manafontReady ? NodeManafontReady : 0));
        }

        public bool HasParadox => (Flags & NodeParadox) != 0;
        public bool HasFirestarter => (Flags & NodeFirestarter) != 0;
        public bool HasThunderhead => (Flags & NodeThunderhead) != 0;
        public bool ManafontReady => (Flags & NodeManafontReady) != 0;
    }

    /// <summary>判断目标是否为首领、木桩，或高难副本中未显式标注 <c>IsBoss</c> 的时间轴首领实体。</summary>
    public static bool IsBossOrHighEndTarget(in BlackMageContext ctx) =>
        ctx.HasTarget
        && TargetQuery.IsBossOrHighEndTarget(ctx.Frame, ctx.Target);

    /// <summary>从当前帧只读上下文采集栈上微前瞻状态（零堆分配）。</summary>
    public static BlackMageMiniState FromContext(in BlackMageContext ctx)
    {
        var gauge = ctx.Gauge;
        var windowRemaining = ctx.NextDowntimeInMs >= 0
            ? Math.Min(ctx.FightRemainingMs, ctx.NextDowntimeInMs)
            : ctx.FightRemainingMs;
        if (ctx.HasTarget)
            windowRemaining = Math.Min(windowRemaining, ctx.TargetAliveMs);
        var suppressFinishers = ctx.IsUntimedDungeonBossFinish
            || (ctx.IsDungeonTrash && ctx.SaveBurst && ctx.PackDying);

        var mp = gauge.InUmbralIce ? (ctx.EffectiveIceMp ?? 0) : (ctx.Mp ?? 0);
        var uh = gauge.InUmbralIce && ctx.IceHeartsPending ? UmbralHeartCap : gauge.UmbralHearts;
        var burst = ctx.BurstWindow;
        var maxPoly = ctx.MaxPolyglot;
        var overcapWindowMs = Math.Max(5_000L, (long)(ctx.GcdMs * BlackMageTuning.Active.PolyOvercapWindowGcds));
        var enochianOvercapSoon = maxPoly > 0
            && gauge.PolyglotStacks >= maxPoly
            && gauge.EnochianRemainingMs > 0
            && gauge.EnochianRemainingMs <= overcapWindowMs;

        var tripleAction = ctx.Level >= TriplecastLevel ? FrameQuery.Action(ctx.Frame, Triplecast.Key) : null;
        var tripleCharges = tripleAction is not null
            && !ctx.SwiftcastActive
            && !ctx.TriplecastActive
            && !PendingEffectQuery.IsActionOnDebounce(ctx.Frame, Triplecast.Key, 1_500)
            && !PendingEffectQuery.IsActionOnDebounce(ctx.Frame, Swiftcast.Key, 1_500)
            && ctx.Ready(Triplecast)
            ? (byte)Math.Clamp((int)(tripleAction.Value.CurrentCharges ?? 0), 0, 2)
            : (byte)0;
        var swiftReady = ctx.Level >= SwiftcastLevel
            && !ctx.SwiftcastActive
            && !ctx.TriplecastActive
            && !PendingEffectQuery.IsActionOnDebounce(ctx.Frame, Triplecast.Key, 1_500)
            && !PendingEffectQuery.IsActionOnDebounce(ctx.Frame, Swiftcast.Key, 1_500)
            && ctx.Ready(Swiftcast);
        var transposeReady = ctx.Level >= TransposeLevel
            && !PendingEffectQuery.IsActionOnDebounce(ctx.Frame, Transpose.Key, BlackMageTrackerSnapshot.TransposeEffectGraceMs)
            && ctx.Ready(Transpose);

        var isMidFightDowntime = ctx.NextDowntimeInMs >= 0
            && ctx.NextDowntimeInMs < ctx.FightRemainingMs;
        var polyDowntimeMaxMs = (long)Math.Round(BlackMageTuning.Active.PolyDowntimeDumpMaxMs);
        var polyDumpDowntime = (ctx.GcdDowntimeImminent
                && ((maxPoly > 0 && gauge.PolyglotStacks >= maxPoly)
                    || (ctx.UsingWorldDowntime && gauge.PolyglotStacks > 0)))
            || (maxPoly > 0
                && gauge.PolyglotStacks >= maxPoly
                && ctx.NextDowntimeInMs is > 0
                && ctx.NextDowntimeInMs <= polyDowntimeMaxMs
                && gauge.EnochianRemainingMs > 0
                && gauge.EnochianRemainingMs <= ctx.NextDowntimeInMs + 5_000);
        return new BlackMageMiniState(
            level: ctx.Level,
            mp: mp,
            umbralHearts: uh,
            astralSoulStacks: (byte)Math.Clamp(gauge.AstralSoulStacks, 0, byte.MaxValue),
            astralFireStacks: gauge.AstralFireStacks,
            umbralIceStacks: gauge.UmbralIceStacks,
            hasParadox: ctx.Level >= ParadoxLevel && gauge.IsParadoxActive,
            hasFirestarter: ctx.Firestarter,
            hasThunderhead: ctx.Thunderhead,
            polyglotStacks: gauge.PolyglotStacks,
            manafontReady: ctx.Level >= ManafontLevel && ctx.Ready(Manafont),
            gcdMs: ctx.GcdMs,
            windowRemainingMs: windowRemaining,
            fireIVCastMs: ResolveBaseCastMs(ctx.Frame, FireIV, ctx.LeyLinesActive),
            flareCastMs: ResolveBaseCastMs(ctx.Frame, Flare, ctx.LeyLinesActive),
            flareStarCastMs: ResolveBaseCastMs(ctx.Frame, FlareStar, ctx.LeyLinesActive),
            cannotHardcast: ctx.CannotHardcast,
            instantReady: ctx.InstantReady,
            suppressFinishers: suppressFinishers,
            blizzardIIICastMs: ResolveBaseCastMs(ctx.Frame, BlizzardIII, ctx.LeyLinesActive, 3_500),
            blizzardIVCastMs: ResolveBaseCastMs(ctx.Frame, BlizzardIV, ctx.LeyLinesActive),
            dotRemainingMs: ctx.DotRemainingMs,
            raidBuffRemainingMs: burst.RemainingMs,
            raidBuffExpectedInMs: burst.ExpectedInMs,
            activeInstantStacks: ctx.ActiveInstantStacks,
            triplecastCharges: tripleCharges,
            swiftcastReady: swiftReady,
            transposeReady: transposeReady,
            aoeOrCleave: ctx.AoeOrCleave,
            dotBlacklisted: ctx.DotBlacklisted,
            skipDot: ctx.SkipDotForDyingTrash,
            enochianOvercapSoon: enochianOvercapSoon,
            isForecastLosslessInstant: ctx.IsForecastLosslessInstant,
            isMidFightDowntime: isMidFightDowntime,
            polyDumpDowntime: polyDumpDowntime,
            aoeDisabled: ctx.Frame.AoeDisabled);
    }

    private static int DefaultWindowSafetyMarginMs => (int)Math.Round(BlackMageTuning.Active.WindowSafetyMarginMs);

    /// <summary>按无量纲安全裕度判断指定读条耗时能否在停手或终战窗口前落定。</summary>
    public static bool CanFitCastBeforeWindowEnd(int castMs, long windowRemainingMs, int? safetyMarginMs = null)
    {
        var margin = safetyMarginMs ?? DefaultWindowSafetyMarginMs;
        if (windowRemainingMs == long.MaxValue)
            return true;
        if (windowRemainingMs <= 0)
            return false;
        return castMs <= 0 || castMs + margin <= windowRemainingMs;
    }

    /// <summary>判断在当前剩余窗口内是否足以咏唱指定基础读条耗时法术（瞬发就绪时恒为 true）。</summary>
    public static bool CanFitSpellInWindow(in BlackMageMiniState state, int baseCastMs) =>
        state.InstantReady || CanFitCastBeforeWindowEnd(baseCastMs, state.WindowRemainingMs);

    /// <summary>判断当前剩余窗口是否已不足以完成灵极冰回魔后转火输出，此时冰相优先打出瞬发悖论。</summary>
    public static bool ShouldPreferIceParadoxForWindowEnd(in BlackMageMiniState state, int blizzardIVCastMs) =>
        state.WindowRemainingMs != long.MaxValue
        && state.HasParadox
        && !CanFitCastBeforeWindowEnd(blizzardIVCastMs + state.GcdMs, state.WindowRemainingMs);

    /// <summary>判断当前是否应激活终战/停手 5–6 GCD 精确微搜索。</summary>
    public static bool IsEndgameSearchActive(in BlackMageMiniState state)
    {
        var maxGcds = BlackMageTuning.Active.EndgameSearchMaxGcds;
        return maxGcds > 0.0
            && !state.IsForecastLosslessInstant
            && !state.AoeOrCleave
            && !state.SuppressFinishers
            && state.Level >= FireIVLevel
            && (state.AstralFireStacks > 0 || state.UmbralIceStacks > 0)
            && state.WindowRemainingMs > 0
            && state.WindowRemainingMs <= (long)Math.Round(maxGcds * state.GcdMs);
    }

    /// <summary>
    /// 终战/停手最后 5–6 GCD 栈上精确微搜索（零堆分配）：
    /// 联合建模咏唱耗时、瞬发资源（三连/即刻/火苗/云砧/异言/悖论）、魔泉、核爆→耀星与绝望收尾，返回最优首步动作与预期得分。
    /// </summary>
    public static bool TryPickEndgameGcd(
        in BlackMageMiniState state,
        out BlackMageEndgameAction bestAction,
        out double bestScore,
        bool injectStep0Instant = false)
    {
        bestAction = BlackMageEndgameAction.None;
        bestScore = 0.0;
        if (!IsEndgameSearchActive(in state))
            return false;

        var activeInstants = state.ActiveInstantStacks;
        if (activeInstants == 0 && state.InstantReady)
            activeInstants = 1;
        if (injectStep0Instant)
            activeInstants = (byte)Math.Min(4, activeInstants + 1);

        var root = new EndgameNode(
            elapsedMs: 0,
            transposeReadyAtMs: state.TransposeReady ? 0L : long.MaxValue,
            mp: state.Mp,
            dotRemainingMs: state.DotRemainingMs,
            af: state.AstralFireStacks,
            ui: state.UmbralIceStacks,
            uh: state.UmbralHearts,
            soul: state.AstralSoulStacks,
            poly: state.PolyglotStacks,
            activeInstants: activeInstants,
            freeSwift: injectStep0Instant ? (byte)0 : (state.SwiftcastReady ? (byte)1 : (byte)0),
            freeTriple: state.TriplecastCharges,
            hasParadox: state.HasParadox,
            hasFirestarter: state.HasFirestarter,
            hasThunderhead: state.HasThunderhead,
            manafontReady: state.ManafontReady);

        bestScore = SearchEndgame(in state, in root, depth: 0, out bestAction);
        return bestAction != BlackMageEndgameAction.None && bestScore > 0.0;
    }

    /// <summary>判断在终战/停手窗口下额外织入 1 层即刻/三连能否严格提升最终总威力（如抢救耀星或末发炽炎）。</summary>
    public static bool ShouldWeaveEndgameInstant(in BlackMageMiniState state)
    {
        if (!IsEndgameSearchActive(in state) || state.InstantReady)
            return false;

        if (!TryPickEndgameGcd(in state, out var baseAction, out var baseScore, injectStep0Instant: false))
            baseScore = 0.0;
        if (!TryPickEndgameGcd(in state, out var boostedAction, out var boostedScore, injectStep0Instant: true))
            return false;

        // 仅当额外瞬发使终战/停手总期望威力严格提升 >= 50p（含抢救高威读条或将同技能抢入濒灭团辅）时才交即刻/三连。
        return boostedScore >= baseScore + 50.0;
    }

    /// <summary>判断在终战/停手窗口下是否应通过星灵移位切冰以立即释放瞬发悖论收尾。</summary>
    public static bool ShouldWeaveEndgameTranspose(in BlackMageMiniState state) =>
        TryPickEndgameGcd(in state, out var action, out _, injectStep0Instant: false)
        && (action == BlackMageEndgameAction.TransposeToIceForParadox
            || action == BlackMageEndgameAction.TransposeToFireForFireIII);

    /// <summary>判断在当前星极火尾窗下是否应以瞬发绝望收尾替代长读条炽炎。</summary>
    public static bool ShouldUseInstantFinisherForWindowEnd(in BlackMageMiniState state)
    {
        if (state.WindowRemainingMs == long.MaxValue)
            return false;

        ref readonly var tune = ref BlackMageTuning.Active;
        var firstCastMs = state.InstantReady ? 0 : state.FireIVCastMs;
        if (!CanFitCastBeforeWindowEnd(firstCastMs, state.WindowRemainingMs))
            return true;

        // 仅余约 1 个 GCD 窗口时（且无法打完炽炎->耀星收尾），瞬发绝望 (630) 严格高于单发炽炎 (540)。
        if (state.WindowRemainingMs <= state.GcdMs + (long)Math.Round(tune.InstantFinisherWindowSlackMs))
        {
            if (state.Level >= FlareStarLevel && state.AstralSoulStacks >= AstralSoulCap - 1)
            {
                var afterFireIv = state.WindowRemainingMs - Math.Max(state.GcdMs, firstCastMs);
                if (CanFitCastBeforeWindowEnd(state.FlareStarCastMs, afterFireIv))
                    return false;
            }

            return true;
        }

        return false;
    }

    /// <summary>
    /// 在灵极冰阶段（如停手灵极魂回蓝后持 2 灵极心满蓝，或持火苗在未满冰层时）量化比较「标准冰四/冰三路线」与
    /// 「非标跳过冰四/直接星灵移位进火路线」的窗口期平均威力，仅当严格提升达到阈值时返回 true。
    /// </summary>
    public static bool ShouldLeaveIceEarlyWithoutBlizzardIV(in BlackMageMiniState state)
    {
        if (state.AoeOrCleave
            || state.Level < FlareStarLevel
            || state.UmbralIceStacks < ElementStackCap
            || state.Mp < 9_000
            || state.UmbralHearts >= UmbralHeartCap
            || state.UmbralHearts == 0)
        {
            return false;
        }

        if (state.WindowRemainingMs != long.MaxValue
            && state.WindowRemainingMs <= (long)Math.Round(BlackMageTuning.Active.EndgameSearchMaxGcds * state.GcdMs))
        {
            return false;
        }

        ref readonly var tune = ref BlackMageTuning.Active;
        var stdPotency = SimulateIceExitRoute(in state, skipBlizzardIV: false, out var stdSteps, out var stdTime);
        var nonStdPotency = SimulateIceExitRoute(in state, skipBlizzardIV: true, out var nonStdSteps, out var nonStdTime);

        var targetSteps = Math.Max(stdSteps, nonStdSteps);
        stdPotency += PadRemainingGcdsWeighted(in state, stdSteps, targetSteps, stdTime);
        nonStdPotency += PadRemainingGcdsWeighted(in state, nonStdSteps, targetSteps, nonStdTime);

        return nonStdPotency >= stdPotency + tune.NonStandardTransposeMinGainPotency;
    }

    /// <summary>
    /// 在不完整灵极冰（1–2 层）且已满魔力、已打完冰悖论并持有火苗时，评估非标星灵移位直切星极火 I 瞬发火 III 的收益。
    /// </summary>
    public static bool ShouldTransposeIncompleteIceWithFirestarter(in BlackMageMiniState state)
    {
        if (state.AoeOrCleave
            || state.Level < FireIIILevel
            || state.UmbralIceStacks is <= 0 or >= ElementStackCap
            || state.HasParadox
            || !state.HasFirestarter
            || state.Mp < 9_000
            || (state.Level >= BlizzardIVLevel && state.UmbralHearts < UmbralHeartCap))
        {
            return false;
        }

        ref readonly var tune = ref BlackMageTuning.Active;
        var b3Potency = WeightPotency(in state, 0, Math.Min((int)state.BlizzardIIICastMs, 2_000), BlizzardIIIBasePotency);
        var f3InAf1Potency = WeightPotency(in state, state.GcdMs, 0, FireIIIBasePotency * 1.4);
        var stdTotal = b3Potency + f3InAf1Potency;

        var directF3Potency = WeightPotency(in state, 0, 0, FireIIIBasePotency * 1.4);
        var nonStdTotal = directF3Potency + PadRemainingGcdsWeighted(in state, 1, 2, state.GcdMs);
        return nonStdTotal >= stdTotal + tune.NonStandardTransposeMinGainPotency;
    }

    /// <summary>
    /// 在 K ≤ 5 步无分配直线推演下比较「常规炽炎/悖论/绝望路线」与「核爆 (+3 星极魂) -> 耀星路线」，
    /// 联合考量 2 分钟团辅尾窗抢进耀星，仅当核爆->耀星总期望威力与时间窗严格占优时返回 true。
    /// </summary>
    public static bool ShouldUseFlareToCompleteFlareStar(in BlackMageMiniState state)
    {
        if (state.AoeDisabled
            || state.Level < FlareStarLevel
            || state.AstralFireStacks <= 0
            || state.SuppressFinishers
            || state.AstralSoulStacks < 3
            || state.AstralSoulStacks >= AstralSoulCap
            || state.Mp < FlareMinMp)
        {
            return false;
        }

        if (state.CannotHardcast && !state.InstantReady)
            return false;

        var firstFlareCast = state.InstantReady ? 0 : state.FlareCastMs;
        if (!CanFitCastBeforeWindowEnd(firstFlareCast, state.WindowRemainingMs))
            return false;

        var timeAfterFlare = (long)Math.Max(state.GcdMs, firstFlareCast);
        if (!CanFitCastBeforeWindowEnd(state.FlareStarCastMs, RemainingWindow(state.WindowRemainingMs, timeAfterFlare)))
            return false;

        // 1. 推演路线 B：核爆 (+3 星极魂) -> 耀星，以及后续若仍余魔力时的收尾。
        SimulateFlareRoute(
            in state,
            firstFlareCast,
            out var potencyB,
            out var stepsB,
            out var timeB,
            out var firestarterB);

        // 2. 推演路线 A：常规炽炎 / 悖论 / 绝望路线。
        SimulateNormalRoute(
            in state,
            out var potencyA,
            out var stepsA,
            out var timeA,
            out var firestarterA);

        // 3. 在相同时间窗口内按循环均摊威力对齐较短分支的剩余 GCD，避免跨长度误判。
        var targetSteps = Math.Max(stepsA, stepsB);
        potencyA += PadRemainingGcdsUnweighted(in state, stepsA, targetSteps, timeA);
        potencyB += PadRemainingGcdsUnweighted(in state, stepsB, targetSteps, timeB);

        if (!state.HasFirestarter)
        {
            var fsBonus = (int)Math.Round(BlackMageTuning.Active.FirestarterTransitionBonus);
            if (firestarterA)
                potencyA += fsBonus;
            if (firestarterB)
                potencyB += fsBonus;
        }

        return potencyB > potencyA;
    }

    /// <summary>
    /// 在高伤团辅仅余不足一发炽炎读条时（扣除当前复唱排队余量，且当前无瞬发、后续仍能凑满耀星），优先瞬发悖论 (540) 抢入团辅。
    /// </summary>
    public static bool ShouldPreferParadoxForBuffExpiry(in BlackMageMiniState state, long raidBuffRemainingMs, long gcdRemainingMs = 0)
    {
        var effectiveRemainingMs = raidBuffRemainingMs - Math.Max(0L, gcdRemainingMs);
        if (state.Level < ParadoxLevel
            || state.AstralFireStacks <= 0
            || !state.HasParadox
            || state.Mp < ParadoxAfMpCost
            || state.AstralSoulStacks >= AstralSoulCap
            || state.InstantReady
            || effectiveRemainingMs is <= 0
            || effectiveRemainingMs >= state.FireIVCastMs + DefaultWindowSafetyMarginMs)
        {
            return false;
        }

        // 仅当打完悖论后仍可凭炽炎凑满 6 层星极魂（或已不足一发炽炎）时，才将悖论提前抢入即将结束的团辅；绝不为此牺牲炽炎/耀星。
        var remainingMp = state.Mp - ParadoxAfMpCost;
        var stacksNeeded = AstralSoulCap - state.AstralSoulStacks;
        return CanAffordFireIvStacks(remainingMp, state.UmbralHearts, stacksNeeded);
    }

    /// <summary>估算当前星极火阶段在时间窗内仍可打出的有效火相法术 GCD 数（用于黑魔纹防空放）。</summary>
    public static int EstimateUsefulFireGcdsRemaining(in BlackMageMiniState state)
    {
        if (state.AstralFireStacks <= 0)
            return 0;

        var mp = state.Mp;
        var uh = state.UmbralHearts;
        var soul = state.AstralSoulStacks;
        var paradox = state.HasParadox;
        long timeMs = 0;
        var count = 0;

        for (var step = 0; step < MaxRolloutSteps + 3; step++)
        {
            if (state.Level >= FlareStarLevel && soul >= AstralSoulCap)
            {
                if (!CanFitCastBeforeWindowEnd(state.FlareStarCastMs, RemainingWindow(state.WindowRemainingMs, timeMs)))
                    break;
                soul = 0;
                timeMs += Math.Max(state.GcdMs, state.FlareStarCastMs);
                count++;
                continue;
            }

            var f4Cost = uh > 0 ? FireIVMpCost : FireIVMpCost * 2;
            if (state.Level >= FireIVLevel && mp >= f4Cost)
            {
                var castMs = step == 0 && state.InstantReady ? 0 : state.FireIVCastMs;
                if (!CanFitCastBeforeWindowEnd(castMs, RemainingWindow(state.WindowRemainingMs, timeMs)))
                    break;
                if (uh > 0)
                {
                    uh--;
                    mp -= FireIVMpCost;
                }
                else
                {
                    mp -= FireIVMpCost * 2;
                }

                if (state.Level >= FlareStarLevel)
                    soul = Math.Min(AstralSoulCap, (byte)(soul + 1));
                timeMs += Math.Max(state.GcdMs, castMs);
                count++;
                continue;
            }

            if (paradox && mp >= ParadoxAfMpCost)
            {
                paradox = false;
                mp -= ParadoxAfMpCost;
                timeMs += state.GcdMs;
                count++;
                continue;
            }

            if (state.Level >= DespairLevel && mp >= DespairMinMp)
            {
                mp = 0;
                timeMs += state.GcdMs;
                count++;
                continue;
            }

            break;
        }

        return count;
    }

    private static double SearchEndgame(
        in BlackMageMiniState state,
        in EndgameNode node,
        int depth,
        out BlackMageEndgameAction bestAction)
    {
        bestAction = BlackMageEndgameAction.None;
        var rem = state.WindowRemainingMs - node.ElapsedMs;
        if (depth >= MaxEndgameSteps || rem <= DefaultWindowSafetyMarginMs)
        {
            if (!state.IsMidFightDowntime || node.Poly == 0)
                return 0.0;
            var maxPoly = MaxPolyglotForLevel(state.Level);
            var keptPoly = state.PolyDumpDowntime
                ? (state.PolyglotStacks < maxPoly ? 0 : Math.Min((int)node.Poly, Math.Max(0, maxPoly - 1)))
                : (int)node.Poly;
            if (state.EnochianOvercapSoon && keptPoly >= maxPoly)
                keptPoly = Math.Max(0, maxPoly - 1);
            var polyBase = state.Level >= XenoglossyLevel ? XenoglossyPotency : FoulPotency;
            return keptPoly * polyBase * 1.15;
        }

        var bestScore = 0.0;
        var canHardcastStep = depth > 0 || !state.CannotHardcast;

        // 1. 满 6 层星极魂、处于 AF3 且可落定耀星时：耀星 (900p) 严格支配同阶候选项，避免后续瞬发把耀星挤出尾窗。
        if (state.Level >= FlareStarLevel && node.Af >= ElementStackCap && node.Soul >= AstralSoulCap)
        {
            if (TryResolveCast(in state, in node, depth, canHardcastStep, state.FlareStarCastMs, rem, out var castMs, out var nextInst, out var nextSwift, out var nextTriple))
            {
                var p = WeightEndgamePotency(in state, node.ElapsedMs, castMs, 500.0 * FireMultiplier(node.Af, node.Ui), depth);
                var nextNode = AdvanceAfterFireSpell(
                    in state,
                    in node,
                    elapsedMs: node.ElapsedMs + Math.Max(state.GcdMs, castMs),
                    remAfter: state.WindowRemainingMs - (node.ElapsedMs + Math.Max(state.GcdMs, castMs)),
                    mp: node.Mp,
                    uh: node.Uh,
                    soul: 0,
                    poly: node.Poly,
                    activeInstants: nextInst,
                    freeSwift: nextSwift,
                    freeTriple: nextTriple,
                    hasParadox: node.HasParadox,
                    hasFirestarter: node.HasFirestarter,
                    hasThunderhead: node.HasThunderhead);
                var score = p + SearchEndgame(in state, in nextNode, depth + 1, out _);
                bestAction = BlackMageEndgameAction.FlareStar;
                return score;
            }
        }

        // 2. 星极火阶段分支。
        if (node.Af > 0)
        {
            var fireMult = FireMultiplier(node.Af, node.Ui);
            var f4Cost = node.Uh > 0 ? FireIVMpCost : FireIVMpCost * 2;

            if (state.Level >= FlareStarLevel && node.Soul >= AstralSoulCap)
            {
                if (TryResolveCast(in state, in node, depth, canHardcastStep, state.FlareStarCastMs, rem, out var castMs, out var nextInst, out var nextSwift, out var nextTriple))
                {
                    var stepTime = Math.Max(state.GcdMs, castMs);
                    var p = WeightEndgamePotency(in state, node.ElapsedMs, castMs, 500.0 * fireMult, depth);
                    var nextNode = AdvanceAfterFireSpell(
                        in state, in node, node.ElapsedMs + stepTime, rem - stepTime,
                        node.Mp, node.Uh, 0, node.Poly, nextInst, nextSwift, nextTriple,
                        node.HasParadox, node.HasFirestarter, node.HasThunderhead);
                    var score = p + SearchEndgame(in state, in nextNode, depth + 1, out _);
                    ConsiderCandidate(BlackMageEndgameAction.FlareStar, score, ref bestAction, ref bestScore);
                }
            }

            if (node.Mp >= f4Cost && (state.Level < FlareStarLevel || node.Soul < AstralSoulCap))
            {
                if (TryResolveCast(in state, in node, depth, canHardcastStep, state.FireIVCastMs, rem, out var castMs, out var nextInst, out var nextSwift, out var nextTriple))
                {
                    var nextMp = node.Mp - f4Cost;
                    var nextUh = node.Uh > 0 ? (byte)(node.Uh - 1) : (byte)0;
                    var nextSoul = state.Level >= FlareStarLevel
                        ? (byte)Math.Min(AstralSoulCap, node.Soul + 1)
                        : node.Soul;
                    var stepTime = Math.Max(state.GcdMs, castMs);
                    var p = WeightEndgamePotency(in state, node.ElapsedMs, castMs, 300.0 * fireMult, depth);
                    var nextNode = AdvanceAfterFireSpell(
                        in state, in node, node.ElapsedMs + stepTime, rem - stepTime,
                        nextMp, nextUh, nextSoul, node.Poly, nextInst, nextSwift, nextTriple,
                        node.HasParadox, node.HasFirestarter, node.HasThunderhead);
                    var score = p + SearchEndgame(in state, in nextNode, depth + 1, out _);
                    ConsiderCandidate(BlackMageEndgameAction.FireIV, score, ref bestAction, ref bestScore);
                }
            }

            if (!state.AoeDisabled && state.Level >= FlareStarLevel && node.Soul >= 3 && node.Soul < AstralSoulCap && node.Mp >= FlareMinMp)
            {
                if (TryResolveCast(in state, in node, depth, canHardcastStep, state.FlareCastMs, rem, out var castMs, out var nextInst, out var nextSwift, out var nextTriple))
                {
                    var nextMp = node.Uh > 0 ? (node.Mp > FlareWithHeartsMpCost ? node.Mp - FlareWithHeartsMpCost : 0u) : 0u;
                    var nextSoul = (byte)Math.Min(AstralSoulCap, node.Soul + 3);
                    var stepTime = Math.Max(state.GcdMs, castMs);
                    var p = WeightEndgamePotency(in state, node.ElapsedMs, castMs, 240.0 * fireMult, depth);
                    var nextNode = AdvanceAfterFireSpell(
                        in state, in node, node.ElapsedMs + stepTime, rem - stepTime,
                        nextMp, 0, nextSoul, node.Poly, nextInst, nextSwift, nextTriple,
                        node.HasParadox, node.HasFirestarter, node.HasThunderhead);
                    var score = p + SearchEndgame(in state, in nextNode, depth + 1, out _);
                    ConsiderCandidate(BlackMageEndgameAction.Flare, score, ref bestAction, ref bestScore);
                }
            }

            if (state.Level >= ParadoxLevel && node.HasParadox && node.Mp >= ParadoxAfMpCost)
            {
                var stepTime = state.GcdMs;
                var p = WeightEndgamePotency(in state, node.ElapsedMs, 0, ParadoxPotency, depth);
                var nextNode = AdvanceAfterFireSpell(
                    in state, in node, node.ElapsedMs + stepTime, rem - stepTime,
                    node.Mp - ParadoxAfMpCost, node.Uh, node.Soul, node.Poly,
                    node.ActiveInstants, node.FreeSwift, node.FreeTriple,
                    hasParadox: false, hasFirestarter: true, node.HasThunderhead);
                var score = p + SearchEndgame(in state, in nextNode, depth + 1, out _);
                ConsiderCandidate(BlackMageEndgameAction.Paradox, score, ref bestAction, ref bestScore);
            }

            if (state.Level >= DespairLevel && node.Mp >= DespairMinMp)
            {
                var baseDespairCast = state.Level >= FlareStarLevel ? 0 : state.FireIVCastMs;
                if (TryResolveCast(in state, in node, depth, canHardcastStep, baseDespairCast, rem, out var castMs, out var nextInst, out var nextSwift, out var nextTriple))
                {
                    var stepTime = Math.Max(state.GcdMs, castMs);
                    var p = WeightEndgamePotency(in state, node.ElapsedMs, castMs, 350.0 * fireMult, depth);
                    var nextNode = AdvanceAfterFireSpell(
                        in state, in node, node.ElapsedMs + stepTime, rem - stepTime,
                        0u, node.Uh, node.Soul, node.Poly, nextInst, nextSwift, nextTriple,
                        node.HasParadox, node.HasFirestarter, node.HasThunderhead);
                    var score = p + SearchEndgame(in state, in nextNode, depth + 1, out _);
                    ConsiderCandidate(BlackMageEndgameAction.Despair, score, ref bestAction, ref bestScore);
                }
            }

            if (node.HasFirestarter && (node.Af < ElementStackCap || node.Mp < DespairMinMp || !canHardcastStep))
            {
                var stepTime = state.GcdMs;
                var p = WeightEndgamePotency(in state, node.ElapsedMs, 0, FireIIIBasePotency * fireMult, depth);
                var nextNode = new EndgameNode(
                    node.ElapsedMs + stepTime,
                    node.TransposeReadyAtMs,
                    node.Mp,
                    node.DotRemainingMs,
                    af: ElementStackCap,
                    ui: 0,
                    uh: node.Uh,
                    soul: node.Soul,
                    poly: node.Poly,
                    activeInstants: node.ActiveInstants,
                    freeSwift: node.FreeSwift,
                    freeTriple: node.FreeTriple,
                    hasParadox: node.HasParadox,
                    hasFirestarter: false,
                    hasThunderhead: node.HasThunderhead,
                    manafontReady: node.ManafontReady);
                var score = p + SearchEndgame(in state, in nextNode, depth + 1, out _);
                ConsiderCandidate(BlackMageEndgameAction.FireIII, score, ref bestAction, ref bestScore);
            }

            var minManafontRemMs = state.IsMidFightDowntime ? 4_000L : 1_000L;
            if (node.Mp < DespairMinMp && (!node.ManafontReady || rem <= minManafontRemMs))
            {
                var b3Cast = node.Af == ElementStackCap
                    ? Math.Min((int)state.BlizzardIIICastMs, 1_750)
                    : (int)state.BlizzardIIICastMs;
                if (rem >= b3Cast + state.GcdMs
                    && TryResolveCast(in state, in node, depth, canHardcastStep, b3Cast, rem, out var castMs, out var nextInst, out var nextSwift, out var nextTriple))
                {
                    var stepTime = Math.Max(state.GcdMs, castMs);
                    var iceMult = IceMultiplier(node.Af);
                    var p = WeightEndgamePotency(in state, node.ElapsedMs, castMs, BlizzardIIIBasePotency * iceMult, depth);
                    var nextNode = new EndgameNode(
                        node.ElapsedMs + stepTime,
                        node.TransposeReadyAtMs,
                        node.Mp,
                        node.DotRemainingMs,
                        af: 0,
                        ui: ElementStackCap,
                        uh: node.Uh,
                        soul: node.Soul,
                        poly: node.Poly,
                        activeInstants: nextInst,
                        freeSwift: nextSwift,
                        freeTriple: nextTriple,
                        hasParadox: state.Level >= ParadoxLevel && node.Af == ElementStackCap ? true : node.HasParadox,
                        hasFirestarter: node.HasFirestarter,
                        hasThunderhead: true,
                        manafontReady: node.ManafontReady);
                    var score = p + SearchEndgame(in state, in nextNode, depth + 1, out _);
                    ConsiderCandidate(BlackMageEndgameAction.BlizzardIII, score, ref bestAction, ref bestScore);
                }

                if (state.Level >= ParadoxLevel
                    && node.Af == ElementStackCap
                    && node.ElapsedMs >= node.TransposeReadyAtMs
                    && rem > 0)
                {
                    var stepTime = state.GcdMs;
                    var p = WeightEndgamePotency(in state, node.ElapsedMs, 0, ParadoxPotency, depth);
                    var nextNode = new EndgameNode(
                        node.ElapsedMs + stepTime,
                        node.ElapsedMs + 5_000L,
                        node.Mp,
                        node.DotRemainingMs,
                        af: 0,
                        ui: 1,
                        uh: node.Uh,
                        soul: node.Soul,
                        poly: node.Poly,
                        activeInstants: node.ActiveInstants,
                        freeSwift: node.FreeSwift,
                        freeTriple: node.FreeTriple,
                        hasParadox: false,
                        hasFirestarter: node.HasFirestarter,
                        hasThunderhead: true,
                        manafontReady: node.ManafontReady);
                    var score = p + SearchEndgame(in state, in nextNode, depth + 1, out _);
                    ConsiderCandidate(BlackMageEndgameAction.TransposeToIceForParadox, score, ref bestAction, ref bestScore);
                }
            }
        }
        else if (node.Ui > 0)
        {
            // 3. 灵极冰阶段分支。
            if (state.Level >= ParadoxLevel && node.HasParadox)
            {
                var stepTime = state.GcdMs;
                var p = WeightEndgamePotency(in state, node.ElapsedMs, 0, ParadoxPotency, depth);
                var nextNode = new EndgameNode(
                    node.ElapsedMs + stepTime,
                    node.TransposeReadyAtMs,
                    node.Mp,
                    node.DotRemainingMs,
                    af: 0,
                    ui: node.Ui,
                    uh: node.Uh,
                    soul: node.Soul,
                    poly: node.Poly,
                    activeInstants: node.ActiveInstants,
                    freeSwift: node.FreeSwift,
                    freeTriple: node.FreeTriple,
                    hasParadox: false,
                    hasFirestarter: node.HasFirestarter,
                    hasThunderhead: node.HasThunderhead,
                    manafontReady: node.ManafontReady);
                var score = p + SearchEndgame(in state, in nextNode, depth + 1, out _);
                ConsiderCandidate(BlackMageEndgameAction.Paradox, score, ref bestAction, ref bestScore);
            }

            if (state.Level >= BlizzardIVLevel
                && (node.Uh < UmbralHeartCap || node.Mp < 9_000)
                && rem >= state.BlizzardIVCastMs + state.GcdMs)
            {
                if (TryResolveCast(in state, in node, depth, canHardcastStep, state.BlizzardIVCastMs, rem, out var castMs, out var nextInst, out var nextSwift, out var nextTriple))
                {
                    var stepTime = Math.Max(state.GcdMs, castMs);
                    var gainMp = (uint)MpForUmbralIce(node.Ui);
                    var nextMp = Math.Min(MaxMp, node.Mp + gainMp);
                    var p = WeightEndgamePotency(in state, node.ElapsedMs, castMs, BlizzardIVPotency, depth);
                    var nextNode = new EndgameNode(
                        node.ElapsedMs + stepTime,
                        node.TransposeReadyAtMs,
                        nextMp,
                        node.DotRemainingMs,
                        af: 0,
                        ui: node.Ui,
                        uh: UmbralHeartCap,
                        soul: node.Soul,
                        poly: node.Poly,
                        activeInstants: nextInst,
                        freeSwift: nextSwift,
                        freeTriple: nextTriple,
                        hasParadox: node.HasParadox,
                        hasFirestarter: node.HasFirestarter,
                        hasThunderhead: node.HasThunderhead,
                        manafontReady: node.ManafontReady);
                    var score = p + SearchEndgame(in state, in nextNode, depth + 1, out _);
                    ConsiderCandidate(BlackMageEndgameAction.BlizzardIV, score, ref bestAction, ref bestScore);
                }
            }

            if (node.HasFirestarter && node.ElapsedMs >= node.TransposeReadyAtMs && !node.HasParadox)
            {
                var stepTime = state.GcdMs;
                var p = WeightEndgamePotency(in state, node.ElapsedMs, 0, FireIIIBasePotency * 1.4, depth);
                var nextNode = new EndgameNode(
                    node.ElapsedMs + stepTime,
                    node.ElapsedMs + 5_000L,
                    node.Mp,
                    node.DotRemainingMs,
                    af: ElementStackCap,
                    ui: 0,
                    uh: node.Uh,
                    soul: node.Soul,
                    poly: node.Poly,
                    activeInstants: node.ActiveInstants,
                    freeSwift: node.FreeSwift,
                    freeTriple: node.FreeTriple,
                    hasParadox: node.Ui == ElementStackCap && node.Uh >= UmbralHeartCap && state.Level >= ParadoxLevel ? true : node.HasParadox,
                    hasFirestarter: false,
                    hasThunderhead: true,
                    manafontReady: node.ManafontReady);
                var score = p + SearchEndgame(in state, in nextNode, depth + 1, out _);
                ConsiderCandidate(BlackMageEndgameAction.TransposeToFireForFireIII, score, ref bestAction, ref bestScore);
            }
            else if (node.Mp >= 9_000 || node.HasFirestarter)
            {
                var f3Cast = node.HasFirestarter
                    ? 0
                    : (node.Ui == ElementStackCap ? Math.Min((int)state.BlizzardIIICastMs, 1_750) : (int)state.BlizzardIIICastMs);
                if (TryResolveCast(in state, in node, depth, canHardcastStep, f3Cast, rem, out var castMs, out var nextInst, out var nextSwift, out var nextTriple))
                {
                    var stepTime = Math.Max(state.GcdMs, castMs);
                    var f3Mult = FireMultiplier(0, node.Ui);
                    var p = WeightEndgamePotency(in state, node.ElapsedMs, castMs, FireIIIBasePotency * f3Mult, depth);
                    var nextNode = new EndgameNode(
                        node.ElapsedMs + stepTime,
                        node.TransposeReadyAtMs,
                        node.Mp,
                        node.DotRemainingMs,
                        af: ElementStackCap,
                        ui: 0,
                        uh: node.Uh,
                        soul: node.Soul,
                        poly: node.Poly,
                        activeInstants: nextInst,
                        freeSwift: nextSwift,
                        freeTriple: nextTriple,
                        hasParadox: node.Ui == ElementStackCap && node.Uh >= UmbralHeartCap && state.Level >= ParadoxLevel ? true : node.HasParadox,
                        hasFirestarter: false,
                        hasThunderhead: true,
                        manafontReady: node.ManafontReady);
                    var score = p + SearchEndgame(in state, in nextNode, depth + 1, out _);
                    ConsiderCandidate(BlackMageEndgameAction.FireIII, score, ref bestAction, ref bestScore);
                }
            }
        }

        // 4. 通晓瞬发高威（异言 / 秽浊）分支。
        if (node.Poly > 0 && state.Level >= FoulLevel)
        {
            var isXeno = state.Level >= XenoglossyLevel;
            var polyCast = isXeno ? 0 : state.FireIVCastMs;
            if (TryResolveCast(in state, in node, depth, canHardcastStep, polyCast, rem, out var castMs, out var nextInst, out var nextSwift, out var nextTriple))
            {
                var stepTime = Math.Max(state.GcdMs, castMs);
                var basePot = isXeno ? XenoglossyPotency : FoulPotency;
                var p = WeightEndgamePotency(in state, node.ElapsedMs, castMs, basePot, depth);
                var nextNode = new EndgameNode(
                    node.ElapsedMs + stepTime,
                    node.TransposeReadyAtMs,
                    node.Mp,
                    node.DotRemainingMs,
                    af: node.Af,
                    ui: node.Ui,
                    uh: node.Uh,
                    soul: node.Soul,
                    poly: (byte)(node.Poly - 1),
                    activeInstants: nextInst,
                    freeSwift: nextSwift,
                    freeTriple: nextTriple,
                    hasParadox: node.HasParadox,
                    hasFirestarter: node.HasFirestarter,
                    hasThunderhead: node.HasThunderhead,
                    manafontReady: node.ManafontReady);
                var overcapPenalty = depth == 0 ? 0.0 : (state.EnochianOvercapSoon && node.Poly >= MaxPolyglotForLevel(state.Level) ? -XenoglossyPotency : 0.0);
                var score = p + overcapPenalty + SearchEndgame(in state, in nextNode, depth + 1, out _);
                ConsiderCandidate(
                    isXeno ? BlackMageEndgameAction.Xenoglossy : BlackMageEndgameAction.Foul,
                    score,
                    ref bestAction,
                    ref bestScore);
            }
        }

        // 5. 云砧雷 DoT（仅当窗口残余 DoT 较短或无法读条需要瞬发填充时纳入分支，控制分支数）。
        if (node.HasThunderhead
            && !state.DotBlacklisted
            && !state.SkipDot
            && state.Level >= ThunderLevel)
        {
            var curDotRem = Math.Max(0L, (long)node.DotRemainingMs - node.ElapsedMs);
            if (curDotRem <= 3_500 || !canHardcastStep || node.Mp < DespairMinMp)
            {
                var stepTime = state.GcdMs;
                var thunderPot = EstimateThunderGainPotency(state.Level, rem, curDotRem);
                var p = WeightEndgamePotency(in state, node.ElapsedMs, 0, thunderPot, depth);
                var newDotMs = (ushort)Math.Clamp(node.ElapsedMs + HighThunderDurationMs, 0L, ushort.MaxValue);
                var nextNode = new EndgameNode(
                    node.ElapsedMs + stepTime,
                    node.TransposeReadyAtMs,
                    node.Mp,
                    newDotMs,
                    af: node.Af,
                    ui: node.Ui,
                    uh: node.Uh,
                    soul: node.Soul,
                    poly: node.Poly,
                    activeInstants: node.ActiveInstants,
                    freeSwift: node.FreeSwift,
                    freeTriple: node.FreeTriple,
                    hasParadox: node.HasParadox,
                    hasFirestarter: node.HasFirestarter,
                    hasThunderhead: false,
                    manafontReady: node.ManafontReady);
                var score = p + SearchEndgame(in state, in nextNode, depth + 1, out _);
                ConsiderCandidate(BlackMageEndgameAction.HighThunder, score, ref bestAction, ref bestScore);
            }
        }

        return bestScore;
    }

    private static EndgameNode AdvanceAfterFireSpell(
        in BlackMageMiniState state,
        in EndgameNode prev,
        long elapsedMs,
        long remAfter,
        uint mp,
        byte uh,
        byte soul,
        byte poly,
        byte activeInstants,
        byte freeSwift,
        byte freeTriple,
        bool hasParadox,
        bool hasFirestarter,
        bool hasThunderhead)
    {
        var manafontReady = prev.ManafontReady;
        var af = prev.Af;
        var minManafontRemMs = state.IsMidFightDowntime ? 4_000L : 1_000L;
        if (manafontReady && af > 0 && mp < DespairMinMp && soul < AstralSoulCap && remAfter > minManafontRemMs)
        {
            mp = MaxMp;
            uh = UmbralHeartCap;
            af = ElementStackCap;
            if (state.Level >= ParadoxLevel)
                hasParadox = true;
            hasThunderhead = true;
            manafontReady = false;
        }

        return new EndgameNode(
            elapsedMs,
            prev.TransposeReadyAtMs,
            mp,
            prev.DotRemainingMs,
            af: af,
            ui: 0,
            uh: uh,
            soul: soul,
            poly: poly,
            activeInstants: activeInstants,
            freeSwift: freeSwift,
            freeTriple: freeTriple,
            hasParadox: hasParadox,
            hasFirestarter: hasFirestarter,
            hasThunderhead: hasThunderhead,
            manafontReady: manafontReady);
    }

    private static bool TryResolveCast(
        in BlackMageMiniState state,
        in EndgameNode node,
        int depth,
        bool canHardcastStep,
        int baseCastMs,
        long remMs,
        out int resolvedCastMs,
        out byte nextInstants,
        out byte nextSwift,
        out byte nextTriple)
    {
        nextInstants = node.ActiveInstants;
        nextSwift = node.FreeSwift;
        nextTriple = node.FreeTriple;

        if (baseCastMs <= 0)
        {
            resolvedCastMs = 0;
            return remMs > DefaultWindowSafetyMarginMs;
        }

        if (nextInstants > 0)
        {
            nextInstants--;
            resolvedCastMs = 0;
            return remMs > DefaultWindowSafetyMarginMs;
        }

        if (!canHardcastStep)
        {
            resolvedCastMs = baseCastMs;
            return false;
        }

        if (CanFitCastBeforeWindowEnd(baseCastMs, remMs))
        {
            resolvedCastMs = baseCastMs;
            return true;
        }

        if (depth >= 1 && remMs > DefaultWindowSafetyMarginMs)
        {
            if (nextSwift > 0)
            {
                nextSwift--;
                resolvedCastMs = 0;
                return true;
            }

            if (nextTriple > 0)
            {
                nextTriple--;
                nextInstants += 2;
                resolvedCastMs = 0;
                return true;
            }
        }

        resolvedCastMs = baseCastMs;
        return false;
    }

    private static void ConsiderCandidate(
        BlackMageEndgameAction candidate,
        double score,
        ref BlackMageEndgameAction bestAction,
        ref double bestScore)
    {
        if (score > bestScore)
        {
            bestScore = score;
            bestAction = candidate;
        }
    }

    private static double WeightEndgamePotency(
        in BlackMageMiniState state,
        long elapsedMs,
        int castMs,
        double basePotency,
        int depth)
    {
        var mult = elapsedMs + castMs <= state.RaidBuffRemainingMs ? RaidBuffMultiplier : 1.0;
        return basePotency * mult * (1.0 + (MaxEndgameSteps - depth) * 0.0001);
    }

    private static double EstimateThunderGainPotency(byte level, long remMs, long currentDotRemMs)
    {
        var (direct, tick, dur) = level >= HighThunderLevel
            ? (HighThunderDirectPotency, HighThunderTickPotency, HighThunderDurationMs)
            : level >= ThunderIIILevel
                ? (120, 50, ThunderIIIDurationMs)
                : (100, 45, ThunderDurationMs);
        var coveredNew = Math.Min(dur, Math.Max(0L, remMs));
        var coveredOld = Math.Min(dur, Math.Max(0L, currentDotRemMs));
        var gainedTicks = Math.Max(0.0, (coveredNew - coveredOld) / 3_000.0);
        return direct + tick * gainedTicks;
    }

    private static double FireMultiplier(byte af, byte ui) => af switch
    {
        3 => 1.8,
        2 => 1.6,
        1 => 1.4,
        _ => ui switch { 3 => 0.7, 2 => 0.8, 1 => 0.9, _ => 1.0 }
    };

    private static double IceMultiplier(byte af) => af switch
    {
        3 => 0.7,
        2 => 0.8,
        1 => 0.9,
        _ => 1.0
    };

    private static double SimulateIceExitRoute(
        in BlackMageMiniState state,
        bool skipBlizzardIV,
        out int steps,
        out long elapsedMs)
    {
        var uh = state.UmbralHearts;
        var mp = state.Mp;
        var paradox = state.HasParadox;
        var firestarter = state.HasFirestarter;
        double total = 0.0;
        steps = 0;
        elapsedMs = 0;

        if (!skipBlizzardIV)
        {
            total += WeightPotency(in state, elapsedMs, state.BlizzardIVCastMs, BlizzardIVPotency);
            elapsedMs += Math.Max(state.GcdMs, state.BlizzardIVCastMs);
            steps++;
            uh = UmbralHeartCap;
            mp = MaxMp;
        }

        if (paradox)
        {
            total += WeightPotency(in state, elapsedMs, 0, ParadoxPotency);
            elapsedMs += state.GcdMs;
            steps++;
        }

        var grantsAfParadox = state.Level >= ParadoxLevel && uh >= UmbralHeartCap;
        var afParadox = grantsAfParadox;
        if (firestarter)
        {
            total += WeightPotency(in state, elapsedMs, 0, FireIIIBasePotency * 1.4);
            elapsedMs += state.GcdMs;
            steps++;
        }
        else if (afParadox && mp >= ParadoxAfMpCost)
        {
            // 7.58 无火苗满 3 心出冰：Transpose(AF1) -> AF1 悖论 (540p, -1600 MP, 赠火苗) -> AF1 火苗爆炎 (406p)。
            total += WeightPotency(in state, elapsedMs, 0, ParadoxPotency);
            mp -= ParadoxAfMpCost;
            afParadox = false;
            elapsedMs += state.GcdMs;
            steps++;
            total += WeightPotency(in state, elapsedMs, 0, FireIIIBasePotency * 1.4);
            elapsedMs += state.GcdMs;
            steps++;
        }
        else
        {
            var f3Cast = Math.Min((int)state.BlizzardIIICastMs, 1_750);
            total += WeightPotency(in state, elapsedMs, f3Cast, FireIIIBasePotency * 0.7);
            elapsedMs += Math.Max(state.GcdMs, f3Cast);
            steps++;
        }

        byte soul = 0;
        var gainedFirestarterForNextIce = false;
        for (var i = 0; i < 10; i++)
        {
            if (soul >= AstralSoulCap)
            {
                total += WeightPotency(in state, elapsedMs, state.FlareStarCastMs, FlareStarPotency);
                elapsedMs += Math.Max(state.GcdMs, state.FlareStarCastMs);
                steps++;
                break;
            }

            var f4Cost = uh > 0 ? FireIVMpCost : FireIVMpCost * 2;
            if (soul >= 3
                && soul < AstralSoulCap
                && mp >= FlareMinMp
                && !CanAffordFireIvStacks(mp, uh, AstralSoulCap - soul)
                && (mp < f4Cost || (soul + 1 < AstralSoulCap && mp - f4Cost < FlareMinMp)))
            {
                total += WeightPotency(in state, elapsedMs, state.FlareCastMs, FlarePotency);
                mp = uh > 0 ? (mp > FlareWithHeartsMpCost ? mp - FlareWithHeartsMpCost : 0u) : 0u;
                uh = 0;
                soul = (byte)Math.Min(AstralSoulCap, soul + 3);
                elapsedMs += Math.Max(state.GcdMs, state.FlareCastMs);
                steps++;
                continue;
            }

            if (afParadox && mp >= ParadoxAfMpCost && ((soul == 0 && uh == 0 && mp <= 3_200) || mp < f4Cost))
            {
                total += WeightPotency(in state, elapsedMs, 0, ParadoxPotency);
                mp -= ParadoxAfMpCost;
                afParadox = false;
                gainedFirestarterForNextIce = true;
                elapsedMs += state.GcdMs;
                steps++;
                continue;
            }

            if (mp >= f4Cost && soul < AstralSoulCap)
            {
                if (uh > 0)
                {
                    uh--;
                    mp -= FireIVMpCost;
                }
                else
                {
                    mp -= FireIVMpCost * 2;
                }

                soul++;
                total += WeightPotency(in state, elapsedMs, state.FireIVCastMs, FireIVPotency);
                elapsedMs += Math.Max(state.GcdMs, state.FireIVCastMs);
                steps++;
                continue;
            }

            if (afParadox && mp >= ParadoxAfMpCost)
            {
                total += WeightPotency(in state, elapsedMs, 0, ParadoxPotency);
                mp -= ParadoxAfMpCost;
                afParadox = false;
                gainedFirestarterForNextIce = true;
                elapsedMs += state.GcdMs;
                steps++;
                continue;
            }

            if (mp >= DespairMinMp)
            {
                total += WeightPotency(in state, elapsedMs, 0, DespairPotency);
                mp = 0;
                elapsedMs += state.GcdMs;
                steps++;
                continue;
            }

            break;
        }

        if (gainedFirestarterForNextIce)
            total += BlackMageTuning.Active.FirestarterTransitionBonus;

        return total;
    }

    private static void SimulateNormalRoute(
        in BlackMageMiniState state,
        out int totalPotency,
        out int steps,
        out long elapsedMs,
        out bool gainedFirestarter)
    {
        var mp = state.Mp;
        var uh = state.UmbralHearts;
        var soul = state.AstralSoulStacks;
        var paradox = state.HasParadox;
        double potencySum = 0.0;
        steps = 0;
        elapsedMs = 0;
        gainedFirestarter = false;

        for (var i = 0; i < MaxRolloutSteps; i++)
        {
            var rem = RemainingWindow(state.WindowRemainingMs, elapsedMs);
            if (soul >= AstralSoulCap)
            {
                var castMs = i == 0 && state.InstantReady ? 0 : state.FlareStarCastMs;
                if (!CanFitCastBeforeWindowEnd(castMs, rem))
                    break;
                potencySum += WeightPotency(in state, elapsedMs, castMs, FlareStarPotency);
                soul = 0;
                elapsedMs += Math.Max(state.GcdMs, castMs);
                steps++;
                continue;
            }

            var f4Cost = uh > 0 ? FireIVMpCost : FireIVMpCost * 2;
            // 若后续步（i > 0）无法仅靠炽炎凑满 6 层星极魂，且再打一发炽炎会低于 800 MP（或已打不出炽炎），则在当前步转入核爆 -> 耀星。
            if (i > 0
                && soul >= 3
                && soul < AstralSoulCap
                && mp >= FlareMinMp
                && !CanAffordFireIvStacks(mp, uh, AstralSoulCap - soul)
                && (mp < f4Cost || (soul + 1 < AstralSoulCap && mp - f4Cost < FlareMinMp)))
            {
                var afterFlareRem = RemainingWindow(rem, Math.Max(state.GcdMs, state.FlareCastMs));
                if (CanFitCastBeforeWindowEnd(state.FlareCastMs, rem)
                    && CanFitCastBeforeWindowEnd(state.FlareStarCastMs, afterFlareRem))
                {
                    mp = uh > 0 ? (mp > FlareWithHeartsMpCost ? mp - FlareWithHeartsMpCost : 0u) : 0u;
                    uh = 0;
                    soul = (byte)Math.Min(AstralSoulCap, soul + 3);
                    potencySum += WeightPotency(in state, elapsedMs, state.FlareCastMs, FlarePotency);
                    elapsedMs += Math.Max(state.GcdMs, state.FlareCastMs);
                    steps++;
                    continue;
                }
            }

            if (paradox && mp >= ParadoxAfMpCost && ((soul == 0 && uh == 0 && mp <= 3_200) || mp < f4Cost))
            {
                if (!CanFitCastBeforeWindowEnd(0, rem))
                    break;
                potencySum += WeightPotency(in state, elapsedMs, 0, ParadoxPotency);
                mp -= ParadoxAfMpCost;
                paradox = false;
                gainedFirestarter = true;
                elapsedMs += state.GcdMs;
                steps++;
                continue;
            }

            if (mp >= f4Cost && soul < AstralSoulCap)
            {
                var castMs = i == 0 && state.InstantReady ? 0 : state.FireIVCastMs;
                if (!CanFitCastBeforeWindowEnd(castMs, rem))
                    break;
                if (uh > 0)
                {
                    uh--;
                    mp -= FireIVMpCost;
                }
                else
                {
                    mp -= FireIVMpCost * 2;
                }

                soul++;
                potencySum += WeightPotency(in state, elapsedMs, castMs, FireIVPotency);
                elapsedMs += Math.Max(state.GcdMs, castMs);
                steps++;
                continue;
            }

            if (paradox && mp >= ParadoxAfMpCost)
            {
                if (!CanFitCastBeforeWindowEnd(0, rem))
                    break;
                potencySum += WeightPotency(in state, elapsedMs, 0, ParadoxPotency);
                mp -= ParadoxAfMpCost;
                paradox = false;
                gainedFirestarter = true;
                elapsedMs += state.GcdMs;
                steps++;
                continue;
            }

            if (mp >= DespairMinMp)
            {
                if (!CanFitCastBeforeWindowEnd(0, rem))
                    break;
                potencySum += WeightPotency(in state, elapsedMs, 0, DespairPotency);
                mp = 0;
                elapsedMs += state.GcdMs;
                steps++;
                continue;
            }

            break;
        }

        totalPotency = (int)Math.Round(potencySum);
    }

    private static void SimulateFlareRoute(
        in BlackMageMiniState state,
        int firstFlareCastMs,
        out int totalPotency,
        out int steps,
        out long elapsedMs,
        out bool gainedFirestarter)
    {
        var mp = state.UmbralHearts > 0
            ? (state.Mp > FlareWithHeartsMpCost ? state.Mp - FlareWithHeartsMpCost : 0u)
            : 0u;
        var soul = (byte)Math.Min(AstralSoulCap, state.AstralSoulStacks + 3);
        var paradox = state.HasParadox;

        double potencySum = WeightPotency(in state, 0, firstFlareCastMs, FlarePotency);
        elapsedMs = Math.Max(state.GcdMs, firstFlareCastMs);
        steps = 1;
        gainedFirestarter = false;

        if (soul >= AstralSoulCap
            && CanFitCastBeforeWindowEnd(state.FlareStarCastMs, RemainingWindow(state.WindowRemainingMs, elapsedMs)))
        {
            potencySum += WeightPotency(in state, elapsedMs, state.FlareStarCastMs, FlareStarPotency);
            soul = 0;
            elapsedMs += Math.Max(state.GcdMs, state.FlareStarCastMs);
            steps++;
        }

        for (var i = steps; i < MaxRolloutSteps; i++)
        {
            var rem = RemainingWindow(state.WindowRemainingMs, elapsedMs);
            if (paradox && mp >= ParadoxAfMpCost)
            {
                if (!CanFitCastBeforeWindowEnd(0, rem))
                    break;
                potencySum += WeightPotency(in state, elapsedMs, 0, ParadoxPotency);
                mp -= ParadoxAfMpCost;
                paradox = false;
                gainedFirestarter = true;
                elapsedMs += state.GcdMs;
                steps++;
                continue;
            }

            if (mp >= DespairMinMp)
            {
                if (!CanFitCastBeforeWindowEnd(0, rem))
                    break;
                potencySum += WeightPotency(in state, elapsedMs, 0, DespairPotency);
                mp = 0;
                elapsedMs += state.GcdMs;
                steps++;
                continue;
            }

            break;
        }

        totalPotency = (int)Math.Round(potencySum);
    }

    private static double WeightPotency(in BlackMageMiniState state, long elapsedMs, int castMs, double basePotency)
    {
        var slackMs = (long)Math.Round(BlackMageTuning.Active.ShortFireBurstAlignmentSlackGcds * state.GcdMs);
        if (slackMs <= 0)
            return basePotency;

        if (state.RaidBuffRemainingMs > 0
            && state.RaidBuffRemainingMs <= slackMs
            && elapsedMs + castMs <= state.RaidBuffRemainingMs)
            return basePotency * RaidBuffMultiplier;

        if (state.RaidBuffExpectedInMs < ushort.MaxValue
            && state.RaidBuffExpectedInMs <= slackMs
            && elapsedMs + castMs >= state.RaidBuffExpectedInMs
            && elapsedMs + castMs <= state.RaidBuffExpectedInMs + 20_000L)
        {
            return basePotency * RaidBuffMultiplier;
        }

        return basePotency;
    }

    private static int PadRemainingGcdsUnweighted(in BlackMageMiniState state, int completedSteps, int targetSteps, long elapsedMs)
    {
        ref readonly var tune = ref BlackMageTuning.Active;
        var margin = (int)Math.Round(tune.WindowSafetyMarginMs);
        var baseline = (int)Math.Round(tune.CycleBaselinePotencyPerGcd);
        var bonus = 0;
        var time = elapsedMs;
        for (var s = completedSteps; s < targetSteps; s++)
        {
            if (state.WindowRemainingMs != long.MaxValue && time + margin > state.WindowRemainingMs)
                break;
            bonus += baseline;
            time += state.GcdMs;
        }

        return bonus;
    }

    private static int PadRemainingGcdsWeighted(in BlackMageMiniState state, int completedSteps, int targetSteps, long elapsedMs)
    {
        ref readonly var tune = ref BlackMageTuning.Active;
        var margin = (int)Math.Round(tune.WindowSafetyMarginMs);
        var baseline = tune.CycleBaselinePotencyPerGcd;
        double bonus = 0.0;
        var time = elapsedMs;
        for (var s = completedSteps; s < targetSteps; s++)
        {
            if (state.WindowRemainingMs != long.MaxValue && time + margin > state.WindowRemainingMs)
                break;
            bonus += WeightPotency(in state, time, 0, baseline);
            time += state.GcdMs;
        }

        return (int)Math.Round(bonus);
    }

    internal static bool CanAffordFireIvStacks(uint mp, byte umbralHearts, int stacksNeeded)
    {
        if (stacksNeeded <= 0)
            return true;

        var heartCasts = Math.Min(umbralHearts, stacksNeeded);
        var noHeartCasts = stacksNeeded - heartCasts;
        var requiredMp = (uint)(heartCasts * FireIVMpCost + noHeartCasts * FireIVMpCost * 2);
        return mp >= requiredMp;
    }

    private static long RemainingWindow(long totalWindowMs, long elapsedMs) =>
        totalWindowMs == long.MaxValue ? long.MaxValue : Math.Max(0L, totalWindowMs - elapsedMs);

    private static int ResolveBaseCastMs(
        ICombatFrame frame,
        ActionCatalogEntry action,
        bool leyLinesActive,
        int defaultCastMs = DefaultSpellCastMs)
    {
        var raw = FrameQuery.Action(frame, action.Key)?.CastTimeMs;
        if (raw is > 0)
            return (int)raw;
        return leyLinesActive ? (int)(defaultCastMs * LeyLinesHasteMultiplier) : defaultCastMs;
    }
}
