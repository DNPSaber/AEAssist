using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Machinist;

namespace AEAssist.ACR.MachinistAI;

/// <summary>机工士策略调度与共享前瞻查询：装配追踪器、单帧缓存、AoE 建议复核与 GCD/oGCD 规则链。</summary>
internal sealed class MachinistPolicy(ICombatTimeline? timelineSource = null)
{
    internal static readonly ActionCatalogKey FlamethrowerKey = new("flamethrower");
    internal const long WildfireHeatReserveMs = 20_000;
    internal const long HeatSequenceMs = MachinistJobFacts.OverheatStacks * MachinistJobFacts.BlazingGcdMs;
    internal const long DowntimeQueenDumpMs = 14_000;
    internal const long DowntimeAbilityDumpMs = 10_000;
    internal const long DowntimeBioblasterSkipMs = 9_000;
    internal const long DowntimeWildfireMinMs = 10_000;
    internal const long DowntimeFullMetalDumpMs = 6_000;
    internal const long DowntimeHeatMinMs = 3_500;
    internal const long ChargeShotNearCapMs = 3_500;
    internal const long ChargeShotPoolWindowMs = 30_000;
    internal const long TwoTargetChargeShotPoolWindowMs = 50_000;
    internal const long DrillNearCapMs = 4_000;
    internal const long DrillPoolWindowMs = 22_000;
    internal const long ReassembleDungeonNearCapMs = 10_000;
    internal const long SupportLeadDeferMs = 5_000;

    private readonly ref struct AdviceEvalState(MachinistPolicy policy, ICallbackContext? context)
    {
        public readonly MachinistPolicy Policy = policy;
        public readonly ICallbackContext? Context = context;
    }

    private readonly ref struct GcdEvalState(
        MachinistPolicy policy,
        ICallbackContext? context,
        MachinistAttackContext attack,
        long? forecastMs,
        long strategyLeadMs)
    {
        public readonly MachinistPolicy Policy = policy;
        public readonly ICallbackContext? Context = context;
        public readonly MachinistAttackContext Attack = attack;
        public readonly long? ForecastMs = forecastMs;
        public readonly long StrategyLeadMs = strategyLeadMs;
    }

    private static readonly CandidateTargetEvaluator<AdviceEvalState> GcdAdviceEvaluator =
        static (ICombatFrame frame, in EntitySnapshot candidate, in AdviceEvalState state, out string? matchedRuleId) =>
            state.Policy.EvaluateGcdCore(
                frame,
                state.Context,
                GcdEvalMode.Execute,
                forecastMs: null,
                strategyLeadMs: Math.Max(0L, frame.ExecutionWindow.GcdRemainingMs ?? 0),
                isPreview: false,
                preResolvedAttack: null,
                aimedAt: candidate,
                out matchedRuleId);

    private static readonly Func<ICombatFrame, EntitySnapshot, ActionCatalogKey, bool> CanAimAdvice =
        static (frame, candidate, key) =>
            AoeTargetingHelper.CanAim(
                frame,
                in candidate,
                key,
                MachinistTargeting.IsConeAction(key)
                    ? MachinistJobFacts.AoeRangeYalms
                    : MachinistJobFacts.WeaponRangeYalms);

    private static readonly GcdForecastEvaluator<GcdEvalState> EvaluateGcdForecast =
        static (ICombatFrame frame, GcdEvalMode mode, ulong _, in GcdEvalState state, out string? matchedRuleId) =>
            state.Policy.EvaluateGcdCore(
                frame,
                state.Context,
                mode,
                state.ForecastMs,
                state.StrategyLeadMs,
                isPreview: false,
                preResolvedAttack: state.Attack,
                aimedAt: null,
                out matchedRuleId);

    private readonly AcrTimelineView _timeline = new();
    private readonly MachinistTracker _tracker = new();
    private FrameSliceMemo<EntitySnapshot, DungeonPackMetrics> _packMemo;
    private FrameSliceMemo<StatusSnapshot, long> _raidMemo;
    private FrameSliceMemo<EntitySnapshot, MachinistConeCoverage> _coneMemo;
    private FrameSliceMemo<EntitySnapshot, int> _circleHitsMemo;
    private FrameSliceMemo<PartyMemberSnapshot, bool> _partyBufferMemo;
    private GcdForecastMemo _gcdForecastMemo;

    /// <summary>重置追踪器、时间轴视图与全部单帧缓存。</summary>
    public void Reset()
    {
        _tracker.Reset();
        _timeline.Reset();
        _timeline.Refresh(timelineSource);
        ResetMemos();
    }

    /// <summary>观测当前帧并更新会话隔离追踪状态与副本时间轴。</summary>
    public void Observe(ICombatFrame frame, long epoch)
    {
        _timeline.Refresh(timelineSource);
        if (_tracker.Observe(frame, epoch, _timeline))
            ResetMemos();
    }

    /// <summary>评估当前帧 GCD 动作。</summary>
    public ResolverResult Gcd(ICombatFrame frame, ICallbackContext? context = null) =>
        Gcd(frame, context, out _);

    /// <summary>评估当前帧 GCD 动作并输出命中规则标识。</summary>
    internal ResolverResult Gcd(ICombatFrame frame, ICallbackContext? context, out string? ruleId)
    {
        if (!ChannelGuard.IsChannelingOrStarting(frame, ChannelGuard.MachinistFlamethrowerStatus, FlamethrowerKey)
            && frame.ExecutionWindow.PrePullOpenMs is not > 0
            && frame.ExecutionWindow.CanSubmitGcd)
        {
            var adviceState = new AdviceEvalState(this, context);
            if (AoeTargetingHelper.TryResolveAdvice(
                    frame,
                    MachinistJobFacts.WeaponRangeYalms,
                    in adviceState,
                    GcdAdviceEvaluator,
                    out var suggested,
                    out ruleId,
                    CanAimAdvice))
            {
                return suggested;
            }
        }

        return EvaluateGcdCore(
            frame,
            context,
            GcdEvalMode.Execute,
            forecastMs: null,
            strategyLeadMs: Math.Max(0L, frame.ExecutionWindow.GcdRemainingMs ?? 0),
            isPreview: false,
            preResolvedAttack: null,
            aimedAt: null,
            out ruleId);
    }

    /// <summary>无副作用只读预估 GCD 动作（用于选敌预览与倒计时归零首发）。</summary>
    internal ResolverResult PreviewGcd(ICombatFrame frame, ICallbackContext? context = null) =>
        EvaluateGcdCore(
            frame,
            context,
            GcdEvalMode.Execute,
            forecastMs: null,
            strategyLeadMs: Math.Max(0L, frame.ExecutionWindow.GcdRemainingMs ?? 0),
            isPreview: true,
            preResolvedAttack: null,
            aimedAt: null,
            out _);

    /// <summary>评估当前帧 oGCD 动作。</summary>
    public ResolverResult Ogcd(ICombatFrame frame, IResolverContext? context = null) =>
        Ogcd(frame, context, out _);

    /// <summary>评估当前帧 oGCD 动作并输出命中规则标识。</summary>
    public ResolverResult Ogcd(ICombatFrame frame, IResolverContext? context, out string? ruleId)
    {
        var ctx = MachinistContext.ForOgcd(frame, context, this, _tracker, _timeline);
        return MachinistOgcdRules.Evaluate(in ctx, out ruleId);
    }

    /// <summary>经 <see cref="GcdForecastMemo"/> 读取或求值非预览帧的 GCD 前瞻决策（预览帧保持纯函数直算）。</summary>
    internal ResolverResult ForecastGcd(
        ICombatFrame frame,
        in MachinistAttackContext attack,
        ICallbackContext? context,
        GcdEvalMode mode,
        long? forecastMs,
        long strategyLeadMs,
        bool isPreview,
        out string? matchedRuleId)
    {
        if (isPreview || frame is MachinistTargeting.PreviewFrame)
        {
            return EvaluateGcdCore(
                frame,
                context,
                mode,
                forecastMs,
                strategyLeadMs,
                isPreview: true,
                preResolvedAttack: attack,
                aimedAt: null,
                out matchedRuleId);
        }

        var saveBurst = SettingQuery.ReadBoolOrDefault(context, MachinistSettings.DungeonSaveBurst, true);
        var wildfireBossOnly = SettingQuery.ReadBoolOrDefault(context, MachinistSettings.WildfireBossOnly, false);
        var extraFlags = PackForecastFlags(saveBurst, wildfireBossOnly, forecastMs, strategyLeadMs);
        var state = new GcdEvalState(this, context, attack, forecastMs, strategyLeadMs);
        return _gcdForecastMemo.GetOrEvaluate(
            frame,
            attack.Target.ObjectId,
            mode,
            extraFlags,
            in state,
            EvaluateGcdForecast,
            out matchedRuleId);
    }

    /// <summary>判断倒计时预拉阶段是否具备整备前置条件。</summary>
    public bool CanPreparePull(ICombatFrame frame) =>
        TryReadLevel(frame, out _)
        && TargetQuery.TryAttackTarget(frame, out _, out _, MachinistJobFacts.WeaponRangeYalms)
        && frame.JobGauge?.Machinist is not { IsOverheated: true }
        && (frame.AoeDisabled || !HasSelfStatus(frame, MachinistJobFacts.FullMetalMachinist));

    /// <summary>记录倒计时归零首发时间戳以保护初始两拍不误插整备。</summary>
    public void BeginCountdownPull(ICombatFrame frame) =>
        _tracker.BeginCountdownPull(frame, Math.Max(MachinistJobFacts.BaseGcdMs, frame.ExecutionWindow.GcdDurationMs ?? 0));

    internal DungeonPackMetrics MeasurePack(ICombatFrame frame, in EntitySnapshot target, bool isPreview)
    {
        if (!DungeonTrashQuery.IsDungeonTrash(frame, in target))
            return new(false, 0, 100f, 100f);

        if (isPreview)
            return DungeonTrashQuery.Measure(frame, in target);

        return FrameMemo.GetDungeonPack(ref _packMemo, frame, in target);
    }

    internal long GetRaidBuffRemainingMs(ICombatFrame frame, ulong targetObjectId, bool isPreview) =>
        isPreview
            ? RaidBuffQuery.ActiveRemainingMs(frame, targetObjectId, excludePlayerSource: true)
            : FrameMemo.GetRaidBuffRemainingMs(ref _raidMemo, frame, targetObjectId, excludePlayerSource: true);

    internal bool HasPartyBuffer(ICombatFrame frame, bool isPreview)
    {
        if (isPreview)
            return RaidBuffQuery.HasPartyBuffer(frame);

        var key1 = frame.Player.ObjectId;
        if (_partyBufferMemo.TryGet(frame.Header, frame.Party, key1, out var cached))
            return cached;

        return _partyBufferMemo.Store(frame.Header, frame.Party, RaidBuffQuery.HasPartyBuffer(frame), key1);
    }

    internal MachinistConeCoverage MeasureCurrentCone(ICombatFrame frame, in MachinistAttackContext attack, bool isPreview)
    {
        if (frame.AoeDisabled)
            return default;

        var player = frame.Player;
        var target = attack.Target;
        if (!MachinistAoe.TryAim(in player, in target, out var cone))
            return default;

        if (isPreview)
            return MeasureCone(frame, in target, frame.Entities.Span, in cone, attack.NativeTarget);

        var spreadUnlocked = Unlocked(frame, MachinistActions.Spread);
        var measureDots = Unlocked(frame, MachinistActions.Bioblaster, attack.NativeTarget);
        var key1 = target.ObjectId;
        var key2 = (measureDots ? 1UL : 0UL) | (spreadUnlocked ? 2UL : 0UL);
        if (_coneMemo.TryGet(frame.Header, frame.Entities, key1, key2, out var cached))
            return cached;

        var coverage = spreadUnlocked
            ? MachinistAoe.MeasureCone(frame, in target, frame.Entities.Span, in cone, measureDots)
            : default;
        return _coneMemo.Store(frame.Header, frame.Entities, coverage, key1, key2);
    }

    internal int CountCircleHits(ICombatFrame frame, in EntitySnapshot target, bool isPreview)
    {
        if (target.PositionYalms is not { } position)
            return 1;

        if (isPreview)
            return TargetQuery.CountHostileInCircle(frame.Entities.Span, position, MachinistJobFacts.AbilityAoeRadiusYalms);

        if (_circleHitsMemo.TryGet(frame.Header, frame.Entities, target.ObjectId, out var cached))
            return cached;

        var hits = TargetQuery.CountHostileInCircle(frame.Entities.Span, position, MachinistJobFacts.AbilityAoeRadiusYalms);
        return _circleHitsMemo.Store(frame.Header, frame.Entities, hits, target.ObjectId);
    }

    internal static ActionCatalogEntry? PickOverheatGcd(in MachinistContext ctx, long? forecastMs)
    {
        var frame = ctx.Frame;
        var attack = ctx.Attack;
        var coverage = ctx.Coverage;
        var nativeTarget = attack.NativeTarget;
        var beforeOverheat = ctx.HasGauge && !ctx.Gauge.IsOverheated;
        // 真机在超荷前会报告过热战技资源不足。预估超荷后的战技时，过热层数由这次超荷提供。
        bool Available(ActionCatalogEntry entry) => beforeOverheat && forecastMs is { } at
            ? ReadyBy(frame, entry, at, nativeTarget, requireResources: false)
            : ReadyForGcd(frame, entry, nativeTarget, forecastMs);

        var heatReady = Available(MachinistActions.HeatShot);
        var target = attack.Target;
        if (coverage.IsPack
            && TargetQuery.CanReach(frame, MachinistActions.Crossbow.Key, in target, MachinistJobFacts.AoeRangeYalms)
            && Available(MachinistActions.Crossbow))
        {
            if (!heatReady)
                return MachinistActions.Crossbow;

            var circleHits = ctx.Policy.CountCircleHits(frame, in target, ctx.IsPreview);
            if (MachinistAoe.PreferCrossbow(frame, attack.Level, coverage.Hits, circleHits, nativeTarget))
                return MachinistActions.Crossbow;
        }

        return heatReady ? MachinistActions.HeatShot : null;
    }

    internal static ActionCatalogEntry? PickTool(in MachinistContext ctx, long? forecastMs, bool reassembled)
    {
        var frame = ctx.Frame;
        var attack = ctx.Attack;
        var coverage = ctx.Coverage;
        var pack = ctx.Pack;
        var saveBurst = ctx.SaveBurst;
        if (coverage.IsPack)
            return PickAoeTool(in ctx, in attack, in coverage, in pack, saveBurst, forecastMs, reassembled);

        ref readonly var tune = ref MachinistTuning.Active;
        var support = ctx.SupportWindow;
        var effectiveRemainingMs = ctx.EffectiveRemainingMs;
        var abilityEndDumpMs = (long)Math.Round(tune.AbilityEndDumpMs);
        var supportLeadDeferMs = (long)Math.Round(tune.SupportLeadDeferMs);
        var toolDeferMaxMs = (long)Math.Round(tune.ToolSupportDeferMaxMs);
        var drillNearCapMs = (long)Math.Round(tune.DrillNearCapMs);
        var drillPoolWindowMs = (long)Math.Round(tune.DrillPoolWindowMs);

        var anchorReady = ReadyForGcd(frame, MachinistActions.Anchor, attack.NativeTarget, forecastMs);
        var drillState = FrameQuery.Action(frame, MachinistActions.Drill.Key);
        var drillReady = ReadyForGcd(frame, MachinistActions.Drill, attack.NativeTarget, forecastMs);
        var holdDrillForDungeon = IsDrillHeldForDungeon(in pack, saveBurst, attack.Level, reassembled, drillState, forecastMs);
        var canReachSupport = support.HasPartyCoordination
            && !support.InSupportWindow
            && support.TimeToNextSupportMs > 0
            && support.TimeToNextSupportMs < effectiveRemainingMs - ctx.NormalGcdMs;
        var deferForImminentSupport = canReachSupport
            && !reassembled
            && effectiveRemainingMs > abilityEndDumpMs
            && support.TimeToNextSupportMs <= supportLeadDeferMs;

        // 空气锚先开启 40 秒复唱并获取电能；未升级的热弹仍排在钻头之后。
        if (anchorReady && attack.Level >= MachinistJobFacts.AirAnchorLevel
            && !(deferForImminentSupport && support.TimeToNextSupportMs <= toolDeferMaxMs))
        {
            return MachinistActions.Anchor;
        }

        if (drillReady && !holdDrillForDungeon
            && (attack.Level < MachinistJobFacts.AirAnchorLevel
                ? !deferForImminentSupport
                : drillState?.CurrentCharges >= 2))
        {
            return MachinistActions.Drill;
        }

        if (anchorReady && !(deferForImminentSupport && support.TimeToNextSupportMs <= toolDeferMaxMs))
            return MachinistActions.Anchor;

        if (ReadyForGcd(frame, MachinistActions.Excavator, attack.NativeTarget, forecastMs)
            && HasSelfStatus(frame, MachinistJobFacts.ExcavatorReady, forecastMs ?? 0)
            && !(deferForImminentSupport
                && (FrameQuery.OwnedStatusRemaining(frame, frame.Player.ObjectId, MachinistJobFacts.ExcavatorReady) ?? 0)
                    > (forecastMs ?? 0) + support.TimeToNextSupportMs + ctx.NormalGcdMs))
        {
            return MachinistActions.Excavator;
        }

        if (ReadyForGcd(frame, MachinistActions.ChainSaw, attack.NativeTarget, forecastMs)
            && !(deferForImminentSupport && support.TimeToNextSupportMs <= toolDeferMaxMs))
        {
            return MachinistActions.ChainSaw;
        }

        if (!drillReady || holdDrillForDungeon)
            return null;

        // 钻头在不影响开场或即将溢出大段复唱的前提下，顺延进即将到来的 2m 团辅窗。
        if (deferForImminentSupport)
            return null;

        // 2 层钻头在不触及满层溢出的前提下，将第 1 层顺延进即将到来的 2m 团辅窗（仅当第 2 层不会在团辅前提前满溢时保留）。
        if (canReachSupport
            && attack.Level >= MachinistJobFacts.EnhancedDrillLevel
            && !reassembled
            && effectiveRemainingMs > abilityEndDumpMs
            && support.TimeToNextSupportMs <= drillPoolWindowMs
            && drillState is { CurrentCharges: 1, NextChargeRemainingMs: { } nextDrillMs }
            && nextDrillMs > (forecastMs ?? 0) + drillNearCapMs
            && nextDrillMs > (forecastMs ?? 0) + support.TimeToNextSupportMs - drillNearCapMs)
        {
            return null;
        }

        // 无团辅配合（单人／四人本 Boss）时，若野火即将转好且不会引发钻头充能溢出，保留最后 1 层钻头进野火。
        if (!support.HasPartyCoordination
            && !frame.BurstDisabled
            && !(pack.IsDungeonTrash && saveBurst && pack.IsDyingPack())
            && attack.Level >= MachinistJobFacts.EnhancedDrillLevel
            && !reassembled
            && ctx.TimelineBurstAllowed
            && effectiveRemainingMs > DowntimeAbilityDumpMs
            && (attack.Target.IsBoss == true || !ctx.WildfireBossOnly)
            && drillState is { CurrentCharges: 1, NextChargeRemainingMs: { } nextWildfireDrillMs }
            && FrameQuery.Action(frame, MachinistActions.Wildfire.Key) is
                { Availability: Availability.Available, IsUnlocked: true, ResolvedId: MachinistJobFacts.Wildfire, CooldownRemainingMs: > 0 and <= 15_000 } wildfireState
            && AcceptsTarget(wildfireState, attack.NativeTarget)
            && wildfireState.CooldownRemainingMs.Value + DowntimeWildfireMinMs <= effectiveRemainingMs
            && nextWildfireDrillMs > (forecastMs ?? 0) + wildfireState.CooldownRemainingMs.Value + HeatSequenceMs)
        {
            return null;
        }

        return MachinistActions.Drill;
    }

    internal static bool ReassembleTargetReady(in MachinistContext ctx, ActionCatalogEntry? nextGcd)
    {
        if (ctx.Coverage.IsPack)
        {
            return (nextGcd == MachinistActions.Spread && IsBaseSpread(ctx.Frame))
                || (IsTool(nextGcd) && nextGcd != MachinistActions.Bioblaster);
        }

        if (ctx.Attack.Level < MachinistJobFacts.AirAnchorLevel && Unlocked(ctx.Frame, MachinistActions.Drill))
            return nextGcd == MachinistActions.Drill;

        return IsTool(nextGcd) || (ctx.Attack.Level < MachinistJobFacts.AirAnchorLevel && nextGcd == MachinistActions.Clean);
    }

    internal static ActionCatalogEntry? ResolveFiller(ICombatFrame frame, long gcdRemainingMs, ulong? nativeTarget)
    {
        if (frame.Player.Combo is not { } combo)
            return null;

        var lastActionId = combo.RemainingMs > gcdRemainingMs ? combo.LastActionId : 0;
        return lastActionId switch
        {
            MachinistJobFacts.SplitShot or MachinistJobFacts.HeatedSplitShot
                when Unlocked(frame, MachinistActions.Slug, nativeTarget) => MachinistActions.Slug,
            MachinistJobFacts.SlugShot or MachinistJobFacts.HeatedSlugShot
                when Unlocked(frame, MachinistActions.Clean, nativeTarget) => MachinistActions.Clean,
            _ => MachinistActions.Split,
        };
    }

    internal static bool ComboExpiresBy(ICombatFrame frame, long deadlineMs) =>
        frame.Player.Combo is
        {
            LastActionId: MachinistJobFacts.SplitShot or MachinistJobFacts.HeatedSplitShot
                or MachinistJobFacts.SlugShot or MachinistJobFacts.HeatedSlugShot,
            RemainingMs: var remainingMs
        }
        && remainingMs > Math.Max(0, frame.ExecutionWindow.GcdRemainingMs ?? 0)
        && remainingMs <= deadlineMs;

    internal static int BatteryGain(ActionCatalogEntry? action) =>
        action == MachinistActions.Anchor || action == MachinistActions.ChainSaw || action == MachinistActions.Excavator
            ? MachinistJobFacts.ToolBattery
            : action == MachinistActions.Clean ? MachinistJobFacts.ComboBattery : 0;

    internal static bool IsTool(ActionCatalogEntry? action) =>
        action == MachinistActions.Anchor
        || action == MachinistActions.ChainSaw
        || action == MachinistActions.Excavator
        || action == MachinistActions.Drill
        || action == MachinistActions.Bioblaster;

    internal static bool FixedToolReadyBy(ICombatFrame frame, ulong? nativeTarget, bool aoe, long deadlineMs) =>
        (ReadyBy(frame, MachinistActions.Anchor, deadlineMs, nativeTarget)
            && (!aoe || FrameQuery.Action(frame, MachinistActions.Anchor.Key)?.ResolvedId == MachinistJobFacts.AirAnchor))
        || ReadyBy(frame, MachinistActions.ChainSaw, deadlineMs, nativeTarget)
        || (HasSelfStatus(frame, MachinistJobFacts.ExcavatorReady) && ReadyBy(frame, MachinistActions.Excavator, deadlineMs, nativeTarget));

    public static bool TryReadLevel(ICombatFrame frame, out byte level) =>
        RoutineGuard.TryActiveLevel(frame, JobId.Machinist, MachinistJobFacts.MinLevel, MachinistJobFacts.MaxLevel, out level);

    internal static bool CanDeferFullMetal(in ExecutionWindow window, long remainingMs, long nextGcdMs)
    {
        // 上一拍可能是烈焰弹的短 GCD；工具技之后仍按常规复唱预留时间。
        var gcdMs = Math.Max(MachinistJobFacts.BaseGcdMs, window.GcdDurationMs ?? 0);
        return remainingMs > nextGcdMs + gcdMs
            + (window.EstimatedLatencyMs ?? 0) + (window.SafetyMarginMs ?? 0);
    }

    public static MachinistConeCoverage MeasureCone(ICombatFrame frame, in EntitySnapshot target,
        ReadOnlySpan<EntitySnapshot> enemies, in AoeCone cone, ulong? nativeTarget = null) =>
        Unlocked(frame, MachinistActions.Spread)
            ? MachinistAoe.MeasureCone(frame, in target, enemies, in cone, Unlocked(frame, MachinistActions.Bioblaster, nativeTarget))
            : default;

    internal static bool ReadyForGcd(ICombatFrame frame, ActionCatalogEntry entry, ulong? nativeTarget, long? forecastMs) =>
        forecastMs is { } at ? ReadyBy(frame, entry, at, nativeTarget) : Ready(frame, entry, nativeTarget);

    internal static bool CanUseSpread(ICombatFrame frame, bool effectiveReassembled)
    {
        if (IsBaseSpread(frame))
            return true;

        return !effectiveReassembled;
    }

    internal static bool Ready(ICombatFrame frame, ActionCatalogEntry entry, ulong? nativeTarget = null) =>
        Ready(FrameQuery.Action(frame, entry.Key), entry, nativeTarget, frame.AoeDisabled);

    internal static bool Ready(ActionStateSnapshot? state, ActionCatalogEntry entry, ulong? nativeTarget = null, bool aoeDisabled = false) =>
        ActionReadyQuery.TryReadyResolved(state, entry, aoeDisabled, out var actual)
        && MachinistActions.Accepts(entry, actual)
        && AcceptsTarget(state, nativeTarget);

    internal static bool AcceptsTarget(ActionStateSnapshot? state, ulong? nativeTarget) =>
        ActionReadyQuery.AcceptsNativeTarget(state, nativeTarget);

    internal static bool ShouldDrainBeforeOverheat(ActionStateSnapshot? state) =>
        state is { CurrentCharges: > 1 };

    internal static bool CanSpendChargeShot(
        ActionStateSnapshot? state,
        in MachinistContext ctx,
        bool willStandaloneHeat)
    {
        if (state is not { CurrentCharges: { } charges, MaximumCharges: { } maxCharges } snapshot)
            return !ctx.PoolForWildfire;

        var support = ctx.SupportWindow;
        if (!support.HasPartyCoordination)
            return !ctx.PoolForWildfire || charges is not 1;

        ref readonly var tune = ref MachinistTuning.Active;
        var poolWindowMs = (long)Math.Round(tune.ChargeShotPoolWindowMs);
        if (ctx.Frame.Player.PositionYalms is { } playerPos
            && TargetQuery.CountHostileInCircle(ctx.Frame.Entities.Span, playerPos, MachinistJobFacts.WeaponRangeYalms) == 2)
        {
            poolWindowMs = (long)Math.Round(tune.TwoTargetChargeShotPoolWindowMs);
        }

        var abilityEndDumpMs = (long)Math.Round(tune.AbilityEndDumpMs);
        var chargeShotNearCapMs = (long)Math.Round(tune.ChargeShotNearCapMs);
        if (ctx.WildfireUp || ctx.IsOverheated || support.InSupportWindow
            || support.TimeToNextSupportMs > poolWindowMs
            || support.TimeToNextSupportMs >= ctx.EffectiveRemainingMs - ctx.NormalGcdMs
            || ctx.EffectiveRemainingMs <= abilityEndDumpMs)
        {
            return true;
        }

        if (charges >= maxCharges || (charges >= maxCharges - 1 && (snapshot.NextChargeRemainingMs ?? long.MaxValue) <= chargeShotNearCapMs))
            return true;

        return willStandaloneHeat && ShouldDrainBeforeOverheat(state);
    }

    internal static int CompareCharge(in ActionStateSnapshot a, in ActionStateSnapshot b)
    {
        var charge = (a.CurrentCharges ?? 0).CompareTo(b.CurrentCharges ?? 0);
        return charge != 0 ? charge : (b.NextChargeRemainingMs ?? long.MaxValue).CompareTo(a.NextChargeRemainingMs ?? long.MaxValue);
    }

    internal static bool HasSelfStatus(ICombatFrame frame, uint status, long afterMs = 0) =>
        FrameQuery.OwnedStatusRemaining(frame, frame.Player.ObjectId, status) > afterMs;

    internal static ResolverResult Self(ActionCatalogEntry entry) =>
        IntentBuild.Ogcd(entry.Key, target: ActionTarget.Self);

    private ResolverResult EvaluateGcdCore(
        ICombatFrame frame,
        ICallbackContext? context,
        GcdEvalMode mode,
        long? forecastMs,
        long strategyLeadMs,
        bool isPreview,
        MachinistAttackContext? preResolvedAttack,
        EntitySnapshot? aimedAt,
        out string? ruleId)
    {
        var ctx = MachinistContext.ForGcd(
            frame,
            context,
            this,
            _tracker,
            _timeline,
            mode,
            forecastMs,
            strategyLeadMs,
            isPreview,
            preResolvedAttack,
            aimedAt);
        return MachinistGcdRules.Evaluate(in ctx, out ruleId);
    }

    private void ResetMemos()
    {
        _packMemo.Reset();
        _raidMemo.Reset();
        _coneMemo.Reset();
        _circleHitsMemo.Reset();
        _partyBufferMemo.Reset();
        _gcdForecastMemo.Reset();
    }

    private static ulong PackForecastFlags(bool saveBurst, bool wildfireBossOnly, long? forecastMs, long strategyLeadMs)
    {
        var flags = (saveBurst ? 1UL : 0UL)
            | (wildfireBossOnly ? 2UL : 0UL)
            | (forecastMs.HasValue ? 4UL : 0UL);
        var cappedForecast = (ulong)Math.Clamp(forecastMs ?? 0L, 0L, 0x0FFF_FFFFL);
        var cappedLead = (ulong)Math.Clamp(strategyLeadMs, 0L, 0x0FFF_FFFFL);
        return flags | (cappedForecast << 3) | (cappedLead << 31);
    }

    private static ActionCatalogEntry? PickAoeTool(
        in MachinistContext ctx,
        in MachinistAttackContext attack,
        in MachinistConeCoverage coverage,
        in DungeonPackMetrics pack,
        bool saveBurst,
        long? forecastMs,
        bool reassembled)
    {
        var frame = ctx.Frame;
        var nativeTarget = attack.NativeTarget;
        bool Available(ActionCatalogEntry entry) => ReadyForGcd(frame, entry, nativeTarget, forecastMs);

        if (HasSelfStatus(frame, MachinistJobFacts.ExcavatorReady, forecastMs ?? 0) && Available(MachinistActions.Excavator))
            return MachinistActions.Excavator;
        if (Available(MachinistActions.ChainSaw))
            return MachinistActions.ChainSaw;

        var saveDyingTrash = pack.IsDungeonTrash && saveBurst && pack.IsDyingPack();
        var skipBioblaster = ctx.IsDotBlacklisted
            || ctx.EffectiveRemainingMs <= DowntimeBioblasterSkipMs
            || saveDyingTrash
            || (pack.IsDungeonTrash && saveBurst && pack.IsDyingPack(maxSingleHp: 30f, maxPackAvgHp: 35f));
        var target = attack.Target;
        if (!reassembled && !skipBioblaster
            && TargetQuery.CanReach(frame, MachinistActions.Bioblaster.Key, in target, MachinistJobFacts.AoeRangeYalms)
            && coverage.NeedsBioblaster(forecastMs ?? 0)
            && Available(MachinistActions.Bioblaster))
        {
            return MachinistActions.Bioblaster;
        }

        // 空气锚提供 20 电能并开启下一轮 40 秒复唱，AoE 也排在填充之前。
        if (Available(MachinistActions.Anchor)
            && FrameQuery.Action(frame, MachinistActions.Anchor.Key)?.ResolvedId == MachinistJobFacts.AirAnchor)
        {
            return MachinistActions.Anchor;
        }

        var drillState = FrameQuery.Action(frame, MachinistActions.Drill.Key);
        if (IsDrillHeldForDungeon(in pack, saveBurst, attack.Level, reassembled, drillState, forecastMs))
            return null;

        var fillerPotency = coverage.Hits * (attack.Level >= MachinistJobFacts.ScattergunLevel
            ? MachinistJobFacts.ScattergunPotency
            : MachinistJobFacts.SpreadPotency);
        // 时间轴禁止毒菌或即将停手时，不再为毒菌保留共享充能。
        return (reassembled && !IsBaseSpread(frame)
            || (skipBioblaster || !Unlocked(frame, MachinistActions.Bioblaster)) && MachinistJobFacts.ToolPotency >= fillerPotency)
            && Available(MachinistActions.Drill)
                ? MachinistActions.Drill
                : null;
    }

    private static bool IsDrillHeldForDungeon(in DungeonPackMetrics pack, bool saveBurst, byte level,
        bool reassembled, ActionStateSnapshot? drillState, long? forecastMs) =>
        pack.IsDungeonTrash
        && saveBurst
        && level >= MachinistJobFacts.EnhancedDrillLevel
        && !reassembled
        && drillState is { MaximumCharges: >= 2, CurrentCharges: < 2 } drill
        && (drill.NextChargeRemainingMs ?? long.MaxValue) > (forecastMs ?? 0) + DrillNearCapMs;

    private static bool ReadyBy(ICombatFrame frame, ActionCatalogEntry entry, long deadlineMs, ulong? nativeTarget,
        bool requireResources = true) =>
        ActionReadyQuery.TryReadyByResolved(
            FrameQuery.Action(frame, entry.Key), entry, deadlineMs, frame.AoeDisabled,
            out var actual, nativeTarget, requireResources)
        && MachinistActions.Accepts(entry, actual);

    private static bool Unlocked(ICombatFrame frame, ActionCatalogEntry entry, ulong? nativeTarget = null) =>
        ActionReadyQuery.TryUnlockedResolved(FrameQuery.Action(frame, entry.Key), out var actual, nativeTarget)
        && MachinistActions.Accepts(entry, actual);

    private static bool IsBaseSpread(ICombatFrame frame) =>
        FrameQuery.Action(frame, MachinistActions.Spread.Key)?.ResolvedId == MachinistJobFacts.SpreadShot;
}
