using System.Globalization;
using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Machinist;

namespace AEAssist.ACR.MachinistAI;

/// <summary>机工士策略调度与共享前瞻查询：装配追踪器、单帧缓存、AoE 建议复核与 GCD/oGCD 规则链。</summary>
internal sealed class MachinistPolicy(ICombatTimeline? timelineSource = null)
{
    internal static readonly ActionCatalogKey FlamethrowerKey = new("flamethrower");
    internal const long HeatSequenceMs = MachinistJobFacts.OverheatStacks * MachinistJobFacts.BlazingGcdMs;
    internal const long FirstToLastHeatShotMs = HeatSequenceMs - MachinistJobFacts.BlazingGcdMs;
    // 跨拍时除宿主延迟和安全余量外，额外为第六发预留结算时间。
    internal const long WildfireLandingMarginMs = 300;
    // 静态时间轴若会损失整轮野火，沿用窄窗的最低结算余量。
    internal const long TightWindowLandingMarginMs = 100;
    internal const long WildfireWaitTailMarginMs = 150;
    // 双插至少预留一次实机回场常见的采样间隔。
    internal const long PairFrameMarginMs = 60;
    // 在实测动画锁之上预留单次网络抖动余量，避免原版客户端 RTT 波动导致宿主关闭本拍第二插。
    internal const long PairLockJitterMarginMs = 60;
    internal const long MaxObservedWeaveLockMs = 950;
    internal static long DowntimeQueenDumpMs => (long)Math.Round(MachinistTuning.Active.QueenEndDumpMs);
    internal const long DowntimeQueenHoldMs = 7_500;
    internal static long DowntimeAbilityDumpMs => (long)Math.Round(MachinistTuning.Active.AbilityEndDumpMs);
    internal const long DowntimeChargeNearCapMs = 15_000;
    internal const long DowntimeBioblasterSkipMs = 9_000;
    internal const long DowntimeWildfireMinMs = 10_000;
    internal const long DowntimeFullMetalDumpMs = 6_000;
    internal const long DowntimeHeatMinMs = 3_500;
    internal const long ChargeShotReserveOneWindowMs = 45_000;
    private static long DrillNearCapMs => (long)Math.Round(MachinistTuning.Active.DrillNearCapMs);
    internal const long ReassembleDungeonNearCapMs = 10_000;
    internal static long SupportLeadDeferMs => (long)Math.Round(MachinistTuning.Active.SupportLeadDeferMs);
    internal const long QueenRaidBuffMinMs = 10_000;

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

    private static readonly CandidateTargetEvaluator<AdviceEvalState> OgcdAdviceEvaluator =
        static (ICombatFrame frame, in EntitySnapshot candidate, in AdviceEvalState state, out string? matchedRuleId) =>
            state.Policy.EvaluateOgcdCore(frame, state.Context, candidate, isPreview: false, out matchedRuleId);

    private static readonly Func<ICombatFrame, EntitySnapshot, ActionCatalogKey, bool> CanAimAdvice =
        MachinistTargeting.CanAimAdvice;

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
    private FrameSliceMemo<EntitySnapshot, long?> _otherEnemyHpMemo;
    private FrameSliceMemo<StatusSnapshot, long> _raidMemo;
    private FrameSliceMemo<EntitySnapshot, MachinistConeCoverage> _coneMemo;
    private FrameSliceMemo<EntitySnapshot, int> _circleHitsMemo;
    private FrameSliceMemo<EntitySnapshot, int> _maxCircleHitsMemo;
    private FrameSliceMemo<PartyMemberSnapshot, bool> _partyBufferMemo;
    private GcdForecastMemo _gcdForecastMemo;
    private readonly MachinistNoSplashFrame _noSplash = new();

    internal ICombatTimeline? TimelineSource => timelineSource;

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

    public bool IsCountdownCancelled => _tracker.IsCountdownCancelled;

    /// <summary>评估当前帧 GCD 动作并输出命中规则标识。</summary>
    internal ResolverResult Gcd(ICombatFrame frame, ICallbackContext? context, out string? ruleId)
    {
        using var filtered = _noSplash.Bind(frame, context);
        frame = filtered ?? frame;
        if (!_tracker.IsCountdownCancelled
            && !ChannelGuard.IsChannelingOrStarting(frame, ChannelGuard.MachinistFlamethrowerStatus, FlamethrowerKey)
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
        using var filtered = _noSplash.Bind(frame, context);
        frame = filtered ?? frame;
        // 过热尾发会立即退热，按本次短 GCD 限制单插，待确认的能力技也占槽。
        var window = frame.ExecutionWindow;
        if (window.GcdDurationMs is > 0 and <= MachinistJobFacts.BlazingGcdMs
            && (window.ConfirmedWeaveCount > 0 || window.SubmittedWeaveReservations > 0))
        {
            ruleId = null;
            return ResolverResult.NoDecision;
        }

        var fallback = EvaluateOgcdCore(frame, context, aimedAt: null, isPreview: false, out var fallbackRuleId);
        if (fallback.Outcome == ResolverOutcome.Execute
            && fallback.Intent.ActionKey == frame.AoeTargeting.ActionKey
            && !_tracker.IsCountdownCancelled
            && !ChannelGuard.IsChannelingOrStarting(frame, ChannelGuard.MachinistFlamethrowerStatus, FlamethrowerKey)
            && window.CanSubmitOgcd)
        {
            var adviceState = new AdviceEvalState(this, context);
            if (AoeTargetingHelper.TryResolveAdvice(
                    frame,
                    MachinistJobFacts.WeaponRangeYalms,
                    in adviceState,
                    OgcdAdviceEvaluator,
                    out var suggested,
                    out ruleId,
                    CanAimAdvice))
            {
                return suggested;
            }
        }

        ruleId = fallbackRuleId;
        return fallback;
    }

    /// <summary>无副作用只读预估 oGCD 动作（用于选敌预览）。</summary>
    internal ResolverResult PreviewOgcd(ICombatFrame frame, ICallbackContext? context = null) =>
        EvaluateOgcdCore(frame, context, aimedAt: null, isPreview: true, out _);

    private ResolverResult EvaluateOgcdCore(
        ICombatFrame frame,
        ICallbackContext? context,
        EntitySnapshot? aimedAt,
        bool isPreview,
        out string? ruleId)
    {
        var ctx = MachinistContext.ForOgcd(frame, context, this, _tracker, _timeline, aimedAt, isPreview);
        var result = MachinistOgcdRules.Evaluate(in ctx, out ruleId);
        if (ruleId == MachinistOgcdRules.WildfireWaitRuleId && result.Outcome == ResolverOutcome.StopLane)
        {
            ruleId = null;
            return ResolverResult.NoDecision;
        }
        return result;
    }

    internal ActionCatalogEntry? ForecastNextGcd(in MachinistContext ogcdCtx)
    {
        var frame = ogcdCtx.Frame;
        var nextGcdMs = ogcdCtx.OgcdNextGcdMs;
        var leadMs = Math.Max(0L, nextGcdMs);
        var advice = frame.AoeTargeting;
        if (!frame.AoeDisabled && advice.IsValid
            && (frame.Encounter.InCombat == true || advice.ObjectId == frame.CurrentTarget.ObjectId)
            && TargetSelection.PhaseOf(frame) != TargetSelectionPhase.Countdown
            && FrameQuery.Action(frame, advice.ActionKey) is { TargetCompatibility: ActionTargetCompatibility.Hostile }
            && TargetSelection.TryFindEntity(frame, advice.ObjectId, out var candidate)
            && CanAimAdvice(frame, candidate, advice.ActionKey))
        {
            var suggested = EvaluateGcdCore(
                frame,
                ogcdCtx.CallbackContext,
                GcdEvalMode.ForecastConstrained,
                nextGcdMs,
                leadMs,
                ogcdCtx.IsPreview,
                preResolvedAttack: null,
                aimedAt: candidate,
                out _);
            if (suggested.Outcome == ResolverOutcome.Execute
                && suggested.Intent.ActionKey == advice.ActionKey
                && MachinistActions.Catalog.TryGetEntry(suggested.Intent.ActionKey, out var adviceEntry))
            {
                return adviceEntry;
            }
        }

        var attack = ogcdCtx.Attack;
        var result = ForecastGcd(
            frame,
            in attack,
            ogcdCtx.CallbackContext,
            GcdEvalMode.ForecastConstrained,
            nextGcdMs,
            leadMs,
            ogcdCtx.IsPreview,
            out _);
        return result.Outcome == ResolverOutcome.Execute
            && MachinistActions.Catalog.TryGetEntry(result.Intent.ActionKey, out var entry)
            ? entry
            : null;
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

        var saveBurst = !frame.DungeonSaveBurstDisabled;
        var wildfireBossOnly = SettingQuery.ReadBoolOrDefault(context, MachinistSettings.WildfireBossOnly, false);
        var autoBattery = UsesAutomaticBattery(context, out _);
        var extraFlags = PackForecastFlags(saveBurst, wildfireBossOnly, autoBattery, forecastMs, strategyLeadMs);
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

    /// <summary>判断倒计时预拉阶段的自身状态前置条件（不要求当前目标已选中或进入射程）。</summary>
    public bool CanPreparePullState(ICombatFrame frame) =>
        TryReadLevel(frame, out _)
        && frame.JobGauge?.Machinist is not { IsOverheated: true }
        && !HasSelfStatus(frame, MachinistJobFacts.FullMetalMachinist);

    /// <summary>判断倒计时预拉阶段是否具备整备前置条件。</summary>
    public bool CanPreparePull(ICombatFrame frame) =>
        CanPreparePullState(frame)
        && TargetQuery.TryAttackTarget(frame, out _, out _, MachinistJobFacts.WeaponRangeYalms);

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

    // 同帧的人偶、枪管和整备共用其他可达目标的剩余血量。预览使用候选切片，不写执行缓存。
    internal long? OtherEnemyHp(ICombatFrame frame, ulong targetId, bool isPreview)
    {
        if (!isPreview && _otherEnemyHpMemo.TryGet(frame.Header, frame.Entities, targetId, out var cached))
            return cached;

        long? total = 0;
        foreach (ref readonly var other in frame.Entities.Span)
        {
            if (other.ObjectId == targetId || other.IsInvincible || other.IsHostile != true || other.IsDead == true
                || other.IsTargetable != true || TargetSelection.Admit(frame, other.ObjectId) != TargetAdmission.Admitted
                || !TargetQuery.CanReach(frame, MachinistActions.Split.Key, in other, MachinistJobFacts.WeaponRangeYalms))
                continue;
            if (other.CurrentHp is not > 0)
            {
                total = null;
                break;
            }
            total += other.CurrentHp.Value;
        }
        return isPreview ? total : _otherEnemyHpMemo.Store(frame.Header, frame.Entities, total, targetId);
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

    internal int CountMaxCircleHits(ICombatFrame frame, in EntitySnapshot target, bool isPreview)
    {
        var maxHits = CountCircleHits(frame, in target, isPreview);
        int bestOverall;
        if (!isPreview && _maxCircleHitsMemo.TryGet(frame.Header, frame.Entities, 0, out var cached))
        {
            bestOverall = cached;
        }
        else
        {
            bestOverall = ComputeMaxCircleHits(frame);
            if (!isPreview)
                _maxCircleHitsMemo.Store(frame.Header, frame.Entities, bestOverall, 0);
        }

        return Math.Max(maxHits, bestOverall);
    }

    private static int ComputeMaxCircleHits(ICombatFrame frame)
    {
        var enemies = frame.Entities.Span;
        var maxHits = 0;
        foreach (ref readonly var entity in enemies)
        {
            if (!TargetQuery.CanBeHitByAoe(in entity) || entity.PositionYalms is not { } pos)
                continue;
            // 双将／将死可在 25m 射程内独立选优，评估过热战技收益时取可达且准入敌群的最佳溅射圆心。
            if (!TargetQuery.CanReach(frame, MachinistActions.Ricochet.Key, in entity, MachinistJobFacts.WeaponRangeYalms)
                || TargetSelection.Admit(frame, entity.ObjectId) != TargetAdmission.Admitted)
                continue;

            var hits = TargetQuery.CountHostileInCircle(enemies, pos, MachinistJobFacts.AbilityAoeRadiusYalms);
            if (hits > maxHits)
                maxHits = hits;
        }

        return maxHits;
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

            var circleHits = ctx.Policy.CountMaxCircleHits(frame, in target, ctx.IsPreview);
            if (MachinistAoe.PreferCrossbow(frame, attack.Level, coverage.Hits, circleHits, nativeTarget))
                return MachinistActions.Crossbow;
        }

        return heatReady ? MachinistActions.HeatShot : null;
    }

    internal static int CountChainSawLineHits(ICombatFrame frame, in EntitySnapshot target)
    {
        if (frame.AoeDisabled)
            return 1;
        if (frame.Player.PositionYalms is not { } origin || target.PositionYalms is not { } targetPos)
            return 1;

        var dx = targetPos.X - origin.X;
        var dz = targetPos.Z - origin.Z;
        var lenSq = dx * dx + dz * dz;
        if (lenSq < 1e-6f)
            return 1;

        var invLen = 1f / MathF.Sqrt(lenSq);
        var dirX = dx * invLen;
        var dirZ = dz * invLen;
        var range = MachinistJobFacts.WeaponRangeYalms;
        const float halfWidth = 2f;

        var hits = 0;
        foreach (ref readonly var entity in frame.Entities.Span)
        {
            if (!TargetQuery.CanBeHitByAoe(entity) || entity.PositionYalms is not { } pos)
                continue;
            var rx = pos.X - origin.X;
            var rz = pos.Z - origin.Z;
            var along = rx * dirX + rz * dirZ;
            var radius = entity.HitboxRadiusYalms ?? 0f;
            if (along + radius < 0f || along - radius > range)
                continue;
            var perp = MathF.Abs(rx * dirZ - rz * dirX);
            if (perp <= halfWidth + radius)
                hits++;
        }

        return Math.Max(1, hits);
    }

    internal static ActionCatalogEntry? PickTool(in MachinistContext ctx, long? forecastMs, bool reassembled,
        bool allowSupportDefer = true, long? protectedDrillCapMs = null)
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
        var uptimeRemainingMs = ctx.UptimeRemainingMs;
        var anchorReady = ReadyForGcd(frame, MachinistActions.Anchor, attack.NativeTarget, forecastMs);
        var sawReady = ReadyForGcd(frame, MachinistActions.ChainSaw, attack.NativeTarget, forecastMs);
        var atMs = Math.Max(0, forecastMs ?? frame.ExecutionWindow.GcdRemainingMs ?? 0);
        var canReachSupport = support.HasPartyCoordination
            && !support.InSupportWindow
            && support.TimeToNextSupportMs > 0
            && support.TimeToNextSupportMs < uptimeRemainingMs - ctx.NormalGcdMs;
        var deferForImminentSupport = allowSupportDefer
            && ctx.TimelineNowMs >= MachinistContext.PartySupportStartMs
            && canReachSupport
            && !reassembled
            && uptimeRemainingMs > DowntimeAbilityDumpMs
            && support.TimeToNextSupportMs <= SupportLeadDeferMs;
        // 团辅前只能借一拍。下拍有冲突、本拍没有填充或当前工具将补满电量时直接启动复唱。
        var deferBatteryTool = deferForImminentSupport
            && support.TimeToNextSupportMs <= (long)Math.Round(tune.ToolSupportDeferMaxMs)
            && ctx.Gauge.Battery + MachinistJobFacts.ToolBattery < MachinistJobFacts.GaugeMax
            && ctx.FillerReady
            && (!sawReady || CanDeferSawForSupport(in ctx, atMs + ctx.NormalGcdMs));

        // 掘地只剩这一拍时不能让满层钻头把预备挤掉。
        var excavatorMs = FrameQuery.OwnedStatusRemaining(frame, frame.Player.ObjectId, MachinistJobFacts.ExcavatorReady) ?? 0;
        var excavatorReady = excavatorMs > atMs && ReadyForGcd(frame, MachinistActions.Excavator, attack.NativeTarget, forecastMs);
        if (excavatorReady && excavatorMs <= atMs + ctx.NormalGcdMs + ctx.TimingMarginMs)
            return MachinistActions.Excavator;

        // 整备能覆盖多个目标时优先顺劈，飞锯仍须在本拍实际就绪。
        if (reassembled && !frame.AoeDisabled)
        {
            var target = attack.Target;
            if (excavatorReady && ctx.Policy.CountCircleHits(frame, in target, ctx.IsPreview) >= 2)
                return MachinistActions.Excavator;
            if (sawReady && CountChainSawLineHits(frame, in target) >= 2)
                return MachinistActions.ChainSaw;
        }

        if (sawReady && uptimeRemainingMs is > 0 and < long.MaxValue)
        {
            // 本拍为第 0 拍。停手时刻不能出手，复唱则向上取整到第一个能打的普通战技位。
            var gcdMs = ctx.NextNormalGcdDurationMs;
            var recastMs = FrameQuery.Action(frame, MachinistActions.ChainSaw.Key)?.CooldownDurationMs
                is > 0 and < long.MaxValue and var measured ? measured : MachinistJobFacts.ChainSawRecastMs;
            var cycleSlots = (recastMs - 1) / gcdMs + 1;
            var lastSlot = (uptimeRemainingMs - 1) / gcdMs;
            // 等团辅时检查最后一轮飞锯之后还剩几拍。与其他工具争位时仍只保护下一轮。
            var spareSlots = deferBatteryTool ? lastSlot % cycleSlots : lastSlot - cycleSlots;
            if (spareSlots == 0)
                return protectedDrillCapMs <= atMs ? MachinistActions.Drill : MachinistActions.ChainSaw;
            if (spareSlots == 1 && attack.Level >= MachinistJobFacts.ExcavatorLevel)
                return MachinistActions.ChainSaw;
            if (deferBatteryTool && SawDelayLosesUseAfterReturn(in ctx, uptimeRemainingMs, gcdMs, recastMs, cycleSlots))
                return MachinistActions.ChainSaw;
        }

        var drillState = FrameQuery.Action(frame, MachinistActions.Drill.Key);
        var drillReady = protectedDrillCapMs.HasValue || ReadyForGcd(frame, MachinistActions.Drill, attack.NativeTarget, forecastMs);
        var holdDrillForDungeon = IsDrillHeldForDungeon(in pack, saveBurst, attack.Level, reassembled, drillState, forecastMs);
        // 未升级的热弹仍排在钻头之后。
        if (attack.Level < MachinistJobFacts.AirAnchorLevel && drillReady && !holdDrillForDungeon)
            return MachinistActions.Drill;

        // 下拍前才会满层时，已就绪的飞锯仍应开复唱，可顺延的掘地则让位。
        var useSaw = sawReady && !deferBatteryTool;
        var useExcavator = excavatorReady && !protectedDrillCapMs.HasValue
            && !(deferForImminentSupport
                && excavatorMs > Math.Max(0L, ctx.StrategyLeadMs) + support.TimeToNextSupportMs + ctx.NormalGcdMs);
        var drillFirst = protectedDrillCapMs is { } capMs
            ? capMs <= atMs || !useSaw
            : drillReady && !holdDrillForDungeon && drillState?.CurrentCharges >= 2;
        if (PickPriorityTool(isPack: false, anchorReady && !deferBatteryTool, useSaw, useExcavator, drillFirst) is { } tool)
            return tool;

        if (!drillReady || holdDrillForDungeon)
            return null;

        // 已交野火时，允许可顺延的钻头给配对超荷所需的连击让位。满层和整备仍受保护。
        if (!reassembled && !protectedDrillCapMs.HasValue && ctx.NeedsComboForWildfirePair)
            return null;

        if (!reassembled && attack.Level >= MachinistJobFacts.EnhancedDrillLevel
            && CanPairLastDrillWithReassemble(in ctx, atMs, drillState))
            return null;

        // 双充能钻头即使临近团辅，也必须先核对满层时间。
        if (deferForImminentSupport && attack.Level < MachinistJobFacts.EnhancedDrillLevel)
            return null;

        // 2 层钻头在不触及满层溢出的前提下，将第 1 层顺延进即将到来的 2m 团辅窗。
        if (canReachSupport
            && attack.Level >= MachinistJobFacts.EnhancedDrillLevel
            && !reassembled
            && uptimeRemainingMs > DowntimeAbilityDumpMs
            && support.TimeToNextSupportMs <= (long)Math.Round(tune.DrillPoolWindowMs)
            && drillState is { CurrentCharges: <= 1, NextChargeRemainingMs: { } nextDrillMs })
        {
            var capRemainingMs = drillState.Value.CurrentCharges == 0
                ? nextDrillMs + MachinistJobFacts.DrillRecastMs
                : nextDrillMs;
            // 钻头本身不产热。只用已有热量或能撑到配对插槽的免费超荷，避免递归预测下一发战技。
            var canPairAfterDrill = ctx.CanPrepareWildfire
                && (ctx.Gauge.Heat >= MachinistJobFacts.HeatCost
                    || ctx.FreeHeatRemainingMs > ctx.NextWeaveDelayMs(forWildfire: false));
            // 满层比团辅早一整拍以上时先用一层。能配对野火时，还要为整段过热留出余量。
            var reserveMs = Math.Max(
                canPairAfterDrill ? HeatSequenceMs + ctx.TimingMarginMs : DrillNearCapMs,
                support.TimeToNextSupportMs - ctx.NormalGcdMs);
            if (capRemainingMs > atMs + reserveMs)
                return null;
        }

        // 无团辅配合（单人／四人本 Boss）时，若野火即将转好且不会引发钻头充能溢出，保留最后 1 层钻头进野火。
        if (!support.HasPartyCoordination
            && !frame.BurstDisabled
            && !ctx.SaveDyingTrash
            && attack.Level >= MachinistJobFacts.EnhancedDrillLevel
            && !reassembled
            && ctx.TimelineBurstAllowed
            && !ctx.DeferWildfire
            && uptimeRemainingMs > DowntimeAbilityDumpMs
            && (attack.Target.IsBoss == true || !ctx.WildfireBossOnly)
            && drillState is { CurrentCharges: 1, NextChargeRemainingMs: { } nextWildfireDrillMs }
            && FrameQuery.Action(frame, MachinistActions.Wildfire.Key) is
                { Availability: Availability.Available, IsUnlocked: true, ResolvedId: MachinistJobFacts.Wildfire, CooldownRemainingMs: > 0 and <= 15_000 } wildfireState
            && AcceptsTarget(wildfireState, attack.NativeTarget)
            // 目标剩余时间已扣除策略前瞻，钻头和野火复唱则都从采样时刻起算。
            && Math.Max(0L, wildfireState.CooldownRemainingMs.Value - Math.Max(0L, ctx.StrategyLeadMs))
                + DowntimeWildfireMinMs <= ctx.TargetRemainingMs
            && nextWildfireDrillMs > wildfireState.CooldownRemainingMs.Value + HeatSequenceMs)
        {
            return null;
        }

        return MachinistActions.Drill;
    }

    // 实际选招和人偶短期预测共用。群攻先打掘地和飞锯，空气锚还要让给可用的毒菌。
    internal static ActionCatalogEntry? PickPriorityTool(
        bool isPack, bool anchorReady, bool sawReady, bool excavatorReady, bool drillFirst)
    {
        if (!isPack && anchorReady)
            return MachinistActions.Anchor;
        if (!isPack && drillFirst)
            return MachinistActions.Drill;
        if (excavatorReady)
            return MachinistActions.Excavator;
        if (sawReady)
            return MachinistActions.ChainSaw;
        return anchorReady ? MachinistActions.Anchor : null;
    }

    // 当前连续可打段允许等团辅后，只有已知后续可打时长才继续比较。每段整批计数，不逐拍推进。
    private static bool SawDelayLosesUseAfterReturn(
        in MachinistContext ctx, long stopMs, long gcdMs, long recastMs, long cycleSlots)
    {
        var endMs = ctx.FightRemainingMs;
        if (stopMs >= endMs || !ctx.Timeline.HasFacts)
            return false;

        var now = ctx.EffectiveNowMs;
        var despawnMs = ctx.TargetDespawnRemainingMs;
        if (despawnMs < endMs)
            endMs = ExtendUptime(ctx.Frame, ctx.Timeline, now, ctx.Attack.Target.ObjectId, despawnMs, endMs);
        if (endMs == long.MaxValue || stopMs >= endMs)
            return false;

        var immediate = new SawSequence(0);
        var delayed = new SawSequence(gcdMs);
        var atMs = 0L;
        while (true)
        {
            if (atMs < stopMs)
            {
                var lastSlot = (stopMs - atMs - 1) / gcdMs;
                immediate.CountSegment(atMs, lastSlot, gcdMs, recastMs, cycleSlots);
                delayed.CountSegment(atMs, lastSlot, gcdMs, recastMs, cycleSlots);
                if (lastSlot == (endMs - atMs - 1) / gcdMs)
                    break;
                atMs += (lastSlot + 1) * gcdMs;
            }

            // 短停手可能正好夹在两拍之间。若挡住下一拍，从回场时刻重新走普通战技节拍。
            if (ctx.DowntimeEndInMs(stopMs) is not { } resumeMs || resumeMs <= stopMs || resumeMs >= endMs)
                break;
            atMs = Math.Max(atMs, resumeMs);
            stopMs = Math.Min(endMs, ctx.Timeline.NextDowntimeStartMs(now, now + resumeMs) - now ?? long.MaxValue);
            // 只要求停手晚于回场，短暂接敌可能还没走到下一拍战技。
            if (stopMs <= resumeMs)
                break;
        }

        return immediate.Saws > delayed.Saws
            || (ctx.Level >= MachinistJobFacts.ExcavatorLevel && immediate.Excavators > delayed.Excavators);
    }

    // 两条路径共用战技节拍，飞锯复唱和最后一发的掘地预备在停手期间照常计时。
    private struct SawSequence(long firstMs)
    {
        private long _lastSawMs;
        private bool _pendingExcavator;
        public long Saws;
        public long Excavators;

        public void CountSegment(long atMs, long lastSlot, long gcdMs, long recastMs, long cycleSlots)
        {
            var elapsed = atMs - _lastSawMs;
            if (_pendingExcavator && elapsed < MachinistJobFacts.ReadyDurationMs)
                Excavators++;
            _pendingExcavator = false;

            var waitMs = Saws == 0 ? firstMs - atMs : recastMs - elapsed;
            var firstSlot = waitMs <= 0 ? 0 : (waitMs - 1) / gcdMs + 1;
            if (firstSlot > lastSlot)
                return;

            var repeats = (lastSlot - firstSlot) / cycleSlots;
            var lastSawSlot = firstSlot + repeats * cycleSlots;
            _lastSawMs = atMs + lastSawSlot * gcdMs;
            _pendingExcavator = lastSawSlot == lastSlot;
            Saws += repeats + 1;
            Excavators += repeats + (_pendingExcavator ? 0 : 1);
        }
    }

    private static bool CanDeferSawForSupport(in MachinistContext ctx, long nextMs)
    {
        var target = ctx.Attack.NativeTarget;
        var window = ctx.Frame.ExecutionWindow;
        return !ReadyBy(ctx.Frame, MachinistActions.Anchor, nextMs, target)
            && !DrillCapsBy(ctx.Frame, target, nextMs)
            && (!ctx.FullMetal || CanDeferFullMetal(in window, ctx.FullMetalRemainingMs, nextMs));
    }

    // 终战前只剩一发单层钻头，整备即将转好时允许先填充。若能开过热，也须留出打完后整备钻头的时间。
    private static bool CanPairLastDrillWithReassemble(in MachinistContext ctx, long atMs, ActionStateSnapshot? drill)
    {
        var fightMs = ctx.FightRemainingMs;
        if (fightMs >= MachinistJobFacts.DrillRecastMs || atMs != ctx.NextGcdMs
            || !ctx.Burst || ctx.IsDungeonTrash || ctx.IsOverheated || ctx.WildfireUp || ctx.SupportWindow.InSupportWindow)
            return false;

        var leadMs = Math.Max(0L, ctx.StrategyLeadMs);
        var endMs = fightMs + leadMs;
        var lockMs = ctx.Frame.ExecutionWindow.WeaveLockBudgetMs ?? MachinistContext.DefaultWeaveLockBudgetMs;
        var latestWeaveMs = atMs + ctx.NormalGcdMs - lockMs - ctx.TimingMarginMs;
        var neededMs = ctx.NormalGcdMs + ctx.TimingMarginMs + (ctx.CanHeat ? HeatSequenceMs : 0);
        return ctx.TargetRemainingMs + leadMs > atMs + neededMs
            && DrillChargeCapMs(drill) > endMs
            && !FixedToolReadyBy(ctx.Frame, ctx.Attack.NativeTarget, false, endMs)
            && !ReadyBy(ctx.Frame, MachinistActions.Reassemble, atMs, null)
            && ReadyBy(ctx.Frame, MachinistActions.Reassemble, latestWeaveMs, null)
            && ctx.FillerReady;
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

    internal static bool ReadyForGcd(ICombatFrame frame, ActionCatalogEntry entry, ulong? nativeTarget, long? forecastMs)
    {
        if (forecastMs is { } at)
            return ReadyBy(frame, entry, at, nativeTarget);

        // 能提前排队不代表飞锯能赶上这个 GCD。与能力技前瞻共用出手边界，不推迟公共冷却。
        var state = FrameQuery.Action(frame, entry.Key);
        return !ActionReadyQuery.IsGcdRetryDeferred(frame, in entry)
            && Ready(state, entry, nativeTarget, frame.AoeDisabled)
            && (entry != MachinistActions.ChainSaw || state?.CooldownRemainingMs is not { } remaining
                || remaining <= (frame.ExecutionWindow.GcdRemainingMs ?? 0));
    }

    internal static bool CanUseSpread(ICombatFrame frame, bool effectiveReassembled)
    {
        if (IsBaseSpread(frame))
            return true;

        return !effectiveReassembled;
    }

    internal static bool Ready(ICombatFrame frame, ActionCatalogEntry entry, ulong? nativeTarget = null) =>
        !ActionReadyQuery.IsGcdRetryDeferred(frame, in entry)
        && Ready(FrameQuery.Action(frame, entry.Key), entry, nativeTarget, frame.AoeDisabled);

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
        if (state is not { CurrentCharges: { } charges, MaximumCharges: not null })
            return !ctx.PoolForWildfire;

        var fightRemainingMs = ctx.FightRemainingMs;
        if (fightRemainingMs <= DowntimeAbilityDumpMs || ctx.WildfireUp || ctx.IsOverheated)
            return true;

        // 全员即将停手时先保留低层充能，即使没有团辅或下轮团辅还很远。
        var drainForHeat = willStandaloneHeat && (ShouldDrainBeforeOverheat(state) || ctx.NeedsChargeDrain);
        if (ctx.NextDowntimeInMs <= DowntimeAbilityDumpMs)
            return drainForHeat || TimeToChargeCap(state) <= DowntimeChargeNearCapMs;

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

        // 双目标的常规攒层窗本身可能长于单层预留窗。
        if (support.InSupportWindow
            || (support.TimeToNextSupportMs > poolWindowMs
                && (support.TimeToNextSupportMs > ChargeShotReserveOneWindowMs || charges > 1 || !support.SupportBurstAllowed))
            || support.TimeToNextSupportMs >= fightRemainingMs - ctx.NormalGcdMs)
        {
            return true;
        }

        // 当前目标即将退场且没有可接替的目标时，也提前防止充能溢出。
        var nearCapMs = ctx.UptimeRemainingMs <= DowntimeAbilityDumpMs
            ? DowntimeChargeNearCapMs
            : (long)Math.Round(tune.ChargeShotNearCapMs);
        return drainForHeat || TimeToChargeCap(state) <= nearCapMs;
    }

    // 两组充能上限与单层复唱相同，层数多者先满，同层优先下一层剩余冷却更短的一组。
    internal static int CompareCharge(in ActionStateSnapshot a, in ActionStateSnapshot b)
    {
        var charge = (a.CurrentCharges ?? 0).CompareTo(b.CurrentCharges ?? 0);
        return charge != 0 ? charge : (b.NextChargeRemainingMs ?? long.MaxValue).CompareTo(a.NextChargeRemainingMs ?? long.MaxValue);
    }

    internal static bool HasSelfStatus(ICombatFrame frame, uint status, long afterMs = 0) =>
        // 禁止溅射期间不能消费的预备状态不应阻止野火和超荷。
        !(frame is MachinistNoSplashFrame { BlocksCircle: true }
            && status is MachinistJobFacts.FullMetalMachinist or MachinistJobFacts.ExcavatorReady)
        && FrameQuery.OwnedStatusRemaining(frame, frame.Player.ObjectId, status) > afterMs;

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
        _otherEnemyHpMemo.Reset();
        _raidMemo.Reset();
        _coneMemo.Reset();
        _circleHitsMemo.Reset();
        _maxCircleHitsMemo.Reset();
        _partyBufferMemo.Reset();
        _gcdForecastMemo.Reset();
    }

    internal static bool UsesAutomaticBattery(ICallbackContext? context, out int threshold)
    {
        var option = SettingQuery.ReadOptionOrDefault(context, MachinistSettings.RobotBattery, MachinistSettings.AutomaticRobotBattery);
        threshold = 0;
        return option == MachinistSettings.AutomaticRobotBattery
            || !int.TryParse(option, CultureInfo.InvariantCulture, out threshold);
    }

    internal static bool CanFinishComboBeforeExcavator(in MachinistContext ctx)
    {
        var support = ctx.SupportWindow;
        var deadlineMs = ctx.ComboDeadlineMs;
        if (ctx.Gauge is not { IsRobotActive: false, IsOverheated: false } gauge
            || gauge.Battery + MachinistJobFacts.ComboBattery != MachinistJobFacts.GaugeMax
            || !UsesAutomaticBattery(ctx.CallbackContext, out _)
            || !ctx.CanWeaveAfterNormalGcd
            || ctx.UptimeRemainingMs <= DowntimeQueenDumpMs
            || ctx.TargetRemainingMs <= deadlineMs
            || (support.RaidBuffRemainingMs > 0 && support.RaidBuffRemainingMs <= deadlineMs - ctx.NextGcdMs)
            || !HasSelfStatus(ctx.Frame, MachinistJobFacts.ExcavatorReady, deadlineMs)
            || ctx.WildfireUp)
        {
            return false;
        }

        // 下一拍必须确实留给掘地，避免挤掉锚、锯或第二层钻头。
        var nativeTarget = ctx.Attack.NativeTarget;
        return ReadyBy(ctx.Frame, MachinistActions.Robot, deadlineMs, null)
            && !ReadyBy(ctx.Frame, MachinistActions.Anchor, deadlineMs, nativeTarget)
            && !ReadyBy(ctx.Frame, MachinistActions.ChainSaw, deadlineMs, nativeTarget)
            && !DrillCapsBy(ctx.Frame, nativeTarget, deadlineMs);
    }

    // 奇数分钟锚后恰有 50 电时，若下轮锚与锯能一起进窗，预留一整轮锚的时间重新攒电。
    // 三次工具产电 60，再打三套连击可到 90。目标将退场、禁爆发或战斗即将结束时不做跨轮拆分。
    internal static bool CanRebuildForSupport(in MachinistContext ctx)
    {
        var support = ctx.SupportWindow;
        var gcd = ctx.NormalGcdMs;
        var lead = Math.Max(support.TimeToNextSupportMs, ctx.TimeToAllowedBurstMs);
        if (ctx.Attack.Level < MachinistJobFacts.ExcavatorLevel || !support.HasPartyBuffer
            || support.InSupportWindow || (!support.SupportBurstAllowed && ctx.TimeToAllowedBurstMs <= support.TimeToNextSupportMs)
            || lead < MachinistJobFacts.AirAnchorRecastMs || lead > MachinistJobFacts.AirAnchorRecastMs + SupportLeadDeferMs + gcd
            || lead - support.TimeToNextSupportMs > gcd
            || ctx.TargetRemainingMs <= lead + MachinistContext.PartySupportDurationMs + DowntimeQueenDumpMs)
        {
            return false;
        }

        var frame = ctx.Frame;
        var nativeTarget = ctx.Attack.NativeTarget;
        var anchor = FrameQuery.Action(frame, MachinistActions.Anchor.Key)?.CooldownRemainingMs;
        var saw = FrameQuery.Action(frame, MachinistActions.ChainSaw.Key)?.CooldownRemainingMs;
        return anchor >= lead - SupportLeadDeferMs - gcd && saw >= lead - gcd
            && ReadyBy(frame, MachinistActions.Anchor, lead, nativeTarget)
            && ReadyBy(frame, MachinistActions.ChainSaw, lead + gcd, nativeTarget);
    }

    // 只考虑现在能消耗的双充能钻头，0/2 在过热内恢复第一层时仍可留作第六发。
    internal static long DrillChargeCapMs(ActionStateSnapshot? drill) => drill switch
    {
        { CurrentCharges: >= 2 } => 0,
        { CurrentCharges: 1, MaximumCharges: not 1, NextChargeRemainingMs: { } next } => next,
        _ => long.MaxValue,
    };

    internal static bool DrillCapsBy(ICombatFrame frame, ulong? nativeTarget, long deadlineMs) =>
        DrillChargeCapMs(FrameQuery.Action(frame, MachinistActions.Drill.Key)) <= deadlineMs
        && ReadyBy(frame, MachinistActions.Drill, deadlineMs, nativeTarget);

    // 按与 CompareCharge 相同的贪心释放顺序逐步模拟五发烈焰弹：每发先推进两组复唱并消耗较紧迫一组的一层，
    // 若任一组仍将触顶则提前在野火前先清一层。
    internal static bool ShouldPrepareChargeShots(ActionStateSnapshot? first, ActionStateSnapshot? second, long firstShotMs)
    {
        var a = TimeToChargeCap(first);
        var b = TimeToChargeCap(second);
        var aMax = MaxWeavableCap(first);
        var bMax = MaxWeavableCap(second);
        var stepMs = firstShotMs + MachinistJobFacts.BlazingRecastAdvanceMs;
        for (var i = 0; i < MachinistJobFacts.OverheatStacks; i++)
        {
            if (a != long.MaxValue)
                a -= stepMs;
            if (b != long.MaxValue)
                b -= stepMs;
            if (a <= 0 || b <= 0)
                return true;

            var canWeaveA = a <= aMax;
            var canWeaveB = b <= bMax;
            if (canWeaveA && (!canWeaveB || a <= b))
                a += MachinistJobFacts.ChargeShotRecastMs;
            else if (canWeaveB)
                b += MachinistJobFacts.ChargeShotRecastMs;
            stepMs = MachinistJobFacts.BlazingGcdMs + MachinistJobFacts.BlazingRecastAdvanceMs;
        }
        return false;
    }

    private static long MaxWeavableCap(ActionStateSnapshot? state) =>
        state is { MaximumCharges: > 0 and var max }
            ? (max - 1) * MachinistJobFacts.ChargeShotRecastMs
            : -1;

    private static long TimeToChargeCap(ActionStateSnapshot? state)
    {
        if (state is not { CurrentCharges: { } count, MaximumCharges: { } max })
            return long.MaxValue;
        if (count >= max)
            return 0;
        return state.Value.NextChargeRemainingMs is { } next
            ? next + (max - count - 1) * MachinistJobFacts.ChargeShotRecastMs
            : long.MaxValue;
    }

    internal static bool ShouldWaitForWildfirePair(in MachinistContext ctx, long sampleGapMs)
    {
        if (ctx.ShouldHoldForCrossCycleWildfire)
            return true;

        var window = ctx.Frame.ExecutionWindow;
        if (ctx.Attack.Level < MachinistJobFacts.WildfireLevel || ctx.Coverage.IsPack
            || !ctx.HasSecondWeave
            || window.ConfirmedWeaveCount != 0 || window.SubmittedWeaveReservations != 0
            || window.GcdDurationMs is not > MachinistJobFacts.BlazingGcdMs)
        {
            return false;
        }

        var lockMs = window.WeaveLockBudgetMs ?? MachinistContext.DefaultWeaveLockBudgetMs;
        var latencyMs = window.EstimatedLatencyMs ?? 0;
        // 第一插实际占用可能超过宿主锁预算，第二插仍须满足宿主的锁、延迟和安全余量。
        var observedLockMs = ctx.Tracker.ObservedWeaveLockMs;
        var observedFirstLockMs = observedLockMs > 0
            ? Math.Min(MaxObservedWeaveLockMs, observedLockMs + PairLockJitterMarginMs)
            : 0L;
        var firstLockMs = Math.Max(lockMs + 2 * latencyMs, observedFirstLockMs);
        var waitTailMarginMs = PairTailMargin(firstLockMs, sampleGapMs);
        var pairLeadMs = firstLockMs + lockMs + ctx.TimingMarginMs + waitTailMarginMs;

        // 副本内亲疏自行可能临时占用第二插。若按实测锁晚插仍能同拍超荷，
        // 且跨拍的普通战技与五发烈焰弹也能赶上野火，就保留这两种选择。
        if (observedLockMs > 0 && ctx.Frame.Encounter is { DutyState: DutyState.InProgress, IsPvp: false })
        {
            var measuredLockMs = ctx.EffectiveFirstWeaveLockMs;
            var measuredMarginMs = PairTailMargin(measuredLockMs, sampleGapMs);
            var measuredLeadMs = measuredLockMs + lockMs + ctx.TimingMarginMs + measuredMarginMs;
            const long lastShotMs = MachinistJobFacts.WildfireDurationMs - 1;
            var latestLeadMs = lastShotMs - ctx.NormalGcdMs - FirstToLastHeatShotMs;
            if (measuredLeadMs <= latestLeadMs && Ready(ctx.Frame, MachinistActions.ArmsLength))
            {
                // 保留防击退后跨拍六发的余地。实测锁超过宿主预算时，只用剩余的完整采样帧吸收抖动。
                pairLeadMs = measuredLeadMs;
                if (observedLockMs > lockMs && sampleGapMs is > 0 and <= 100)
                {
                    var sampledLeadMs = latestLeadMs - lastShotMs % sampleGapMs;
                    pairLeadMs += Math.Clamp(sampledLeadMs - measuredLeadMs, 0L, PairLockJitterMarginMs);
                }
                waitTailMarginMs = measuredMarginMs;
            }
        }

        var nextGcdMs = ctx.OgcdNextGcdMs;
        var waitTargetMs = ctx.TimelineNowMs + nextGcdMs - pairLeadMs;
        return nextGcdMs > pairLeadMs
            && ctx.TargetRemainingMs > DowntimeWildfireMinMs + nextGcdMs - pairLeadMs + WildfireWaitTailMarginMs
            && MachinistBurstForecast.Allows(in ctx, waitTargetMs)
            && MachinistBurstForecast.Allows(in ctx, waitTargetMs + waitTailMarginMs)
            && (!ctx.FreeHeat || ctx.FreeHeatRemainingMs > nextGcdMs);
    }

    // 野火要等到采样帧才能提交，第一插解锁后还要等下一次采样才能交超荷。
    private static long PairTailMargin(long firstLockMs, long sampleGapMs) =>
        sampleGapMs is > 0 and <= 100
            ? Math.Max(PairFrameMarginMs, sampleGapMs + (sampleGapMs - firstLockMs % sampleGapMs) % sampleGapMs)
            : PairFrameMarginMs;

    internal static long ExtendUptime(
        ICombatFrame frame,
        AcrTimelineView timeline,
        long effectiveNowMs,
        ulong currentTargetObjectId,
        long remainingMs,
        long limitMs)
    {
        foreach (ref readonly var entity in frame.Entities.Span)
        {
            if (entity.ObjectId == currentTargetObjectId || entity.IsInvincible || entity.IsHostile != true)
                continue;
            if (!TargetQuery.CanReach(frame, MachinistActions.Split.Key, in entity, MachinistJobFacts.WeaponRangeYalms)
                || TargetSelection.Admit(frame, entity.ObjectId) != TargetAdmission.Admitted)
                continue;
            if (timeline.TargetDespawnMs(entity.DataId, effectiveNowMs) is not { } otherDespawnMs
                || otherDespawnMs - effectiveNowMs >= limitMs)
                return limitMs;
            remainingMs = Math.Max(remainingMs, otherDespawnMs - effectiveNowMs);
        }
        return remainingMs;
    }

    private static ulong PackForecastFlags(bool saveBurst, bool wildfireBossOnly, bool autoBattery, long? forecastMs, long strategyLeadMs)
    {
        var flags = (saveBurst ? 1UL : 0UL)
            | (wildfireBossOnly ? 2UL : 0UL)
            | (autoBattery ? 4UL : 0UL)
            | (forecastMs.HasValue ? 8UL : 0UL);
        var cappedForecast = (ulong)Math.Clamp(forecastMs ?? 0L, 0L, 0x0FFF_FFFFL);
        var cappedLead = (ulong)Math.Clamp(strategyLeadMs, 0L, 0x0FFF_FFFFL);
        return flags | (cappedForecast << 4) | (cappedLead << 32);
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

        var saveDyingTrash = ctx.SaveDyingTrash;
        var bioblasterSkipMs = coverage.Hits <= 3 ? 12_000L : DowntimeBioblasterSkipMs;
        var skipBioblaster = ctx.IsDotBlacklisted
            || ctx.TargetRemainingMs <= bioblasterSkipMs
            || saveDyingTrash
            || (pack.IsDungeonTrash && saveBurst && pack.IsDyingPack(maxSingleHp: 30f, maxPackAvgHp: 35f));
        var target = attack.Target;
        var drillState = FrameQuery.Action(frame, MachinistActions.Drill.Key);
        var drillCapped = drillState is { MaximumCharges: >= 2, CurrentCharges: >= 2 };

        // 满层时先用可命中的毒菌开启充能。整备仍优先留给掘地或飞锯。
        var useBioblaster = !reassembled && !skipBioblaster
            && TargetQuery.CanReach(frame, MachinistActions.Bioblaster.Key, in target, MachinistJobFacts.AoeRangeYalms)
            && coverage.NeedsBioblaster(forecastMs ?? 0)
            && Available(MachinistActions.Bioblaster);
        if (drillCapped && useBioblaster)
            return MachinistActions.Bioblaster;

        var excavatorReady = HasSelfStatus(frame, MachinistJobFacts.ExcavatorReady, forecastMs ?? 0)
            && Available(MachinistActions.Excavator);
        if (PickPriorityTool(isPack: true, anchorReady: false, Available(MachinistActions.ChainSaw),
                excavatorReady, drillFirst: false) is { } tool)
            return tool;

        if (useBioblaster)
            return MachinistActions.Bioblaster;

        // 空气锚提供 20 电能并开启下一轮 40 秒复唱，AoE 也排在填充之前。
        if (Available(MachinistActions.Anchor)
            && FrameQuery.Action(frame, MachinistActions.Anchor.Key)?.ResolvedId == MachinistJobFacts.AirAnchor)
        {
            return MachinistActions.Anchor;
        }

        if (IsDrillHeldForDungeon(in pack, saveBurst, attack.Level, reassembled, drillState, forecastMs))
            return null;

        var fillerPotency = coverage.Hits * (attack.Level >= MachinistJobFacts.ScattergunLevel
            ? MachinistJobFacts.ScattergunPotency
            : MachinistJobFacts.SpreadPotency);
        // 毒菌仍在跳时若钻头已满 2 层且钻头威力高于散弹填充，先打 1 层钻头防止充能溢出；时间轴禁止毒菌或即将停手时同样放行钻头。
        return (reassembled && !IsBaseSpread(frame)
            || (drillCapped || skipBioblaster || !Unlocked(frame, MachinistActions.Bioblaster)) && MachinistJobFacts.ToolPotency >= fillerPotency)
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
