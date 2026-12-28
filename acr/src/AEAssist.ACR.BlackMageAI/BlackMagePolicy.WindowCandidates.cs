using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.BlackMage.BlackMageActions;
using static AEAssist4.Jobs.BlackMage.BlackMageJobFacts;

namespace AEAssist.ACR.BlackMageAI;

/// <summary>
/// B12 黑魔受限窗口接管（v3 候选 + 纯前瞻）：
/// 仅在受限移动/读条窗口（<see cref="BlackMageContext.CastConstrained"/>）为 <c>Gcd:blackmage-gcd-window</c> 产出候选；
/// 非受限帧返回 0 项，由既有 <c>Gcd:blackmage-gcd</c> resolver 继续处理。候选构建与纯前瞻只做纯求值：
/// 不写 tracker 状态、不写承诺、不清一次性请求、不驱动 P11；受理通知只记录受理事实，效果与清理仍由 Observe 的
/// 执行历史/量谱证据路径建立与回收。
/// </summary>
internal sealed partial class BlackMagePolicy
{
    /// <summary>候选构建绑定的 resolver 名称（与 <c>BlackMagePackageEntry</c> 声明一致，诊断键为 Gcd:blackmage-gcd-window）。</summary>
    internal const string WindowGcdResolverName = "blackmage-gcd-window";

    /// <summary>把只读 <see cref="DecisionView"/> 适配为设置读取上下文；单线程复用实例以避免每次评估堆分配，不改任何宿主状态。</summary>
    private sealed class DecisionViewContext : ICallbackContext
    {
        private DecisionView _view;

        public void Bind(in DecisionView view) => _view = view;

        public void Reset() => _view = default;

        public long ExecutionEpoch => _view.ExecutionEpoch;

        public InvocationIdentity Invocation => _view.InvocationKey;

        public bool TryGetSetting(string key, out SettingValue value) => _view.SettingsRead.TryGetSetting(key, out value);
    }

    private readonly DecisionViewContext _decisionViewContext = new();
    private readonly OpenWindowFrameView _openWindowFrameView = new();

    /// <summary>纯前瞻排队窗关闭时的零分配帧包装：仅把 <see cref="ExecutionWindow.CanSubmitGcd"/> 视图置为 true，其余全部转发原帧，避免装箱 1.9 KB 的 <see cref="CombatFrame"/>。</summary>
    private sealed class OpenWindowFrameView : ICombatFrame
    {
        private ICombatFrame? _inner;

        public void Bind(ICombatFrame inner) => _inner = inner;

        public void Reset() => _inner = null;

        private ICombatFrame Inner => _inner!;

        public CombatFrameHeader Header => Inner.Header;
        public PlayerSnapshot Player => Inner.Player;
        public CurrentTargetSnapshot CurrentTarget => Inner.CurrentTarget;
        public ReadOnlyMemory<PartyMemberSnapshot> Party => Inner.Party;
        public ReadOnlyMemory<EntitySnapshot> Entities => Inner.Entities;
        public ReadOnlyMemory<StatusSnapshot> Statuses => Inner.Statuses;
        public JobGaugePayload? JobGauge => Inner.JobGauge;
        public ReadOnlyMemory<ActionStateSnapshot> ActionStates => Inner.ActionStates;
        public bool? IsActionTargetReachable(ActionCatalogKey action, ulong targetObjectId) => Inner.IsActionTargetReachable(action, targetObjectId);
        public bool IsGcdRetryDeferred(ActionCatalogKey action, ulong targetObjectId) => Inner.IsGcdRetryDeferred(action, targetObjectId);
        public EncounterSnapshot Encounter => Inner.Encounter;
        public ExecutionWindow ExecutionWindow => Inner.ExecutionWindow with { CanSubmitGcd = true };
        public CombatEventBatch Events => Inner.Events;
        public ExecutionHistory ExecutionHistory => Inner.ExecutionHistory;
        public PriorityRequestHistory PriorityRequestHistory => Inner.PriorityRequestHistory;
        public TargetMemorySnapshot TargetMemory => Inner.TargetMemory;
        public ActionStateIndex ActionIndex => Inner.ActionIndex;
        public StatusIndex StatusIndex => Inner.StatusIndex;
        public EntityIndex EntityIndex => Inner.EntityIndex;
        public EnemyListSnapshot EnemyList => Inner.EnemyList;
        public ReadOnlyMemory<BlockedTarget> BlockedTargets => Inner.BlockedTargets;
        public AoeTargetingDecision AoeTargeting => Inner.AoeTargeting;
        public bool AutoMitigationEnabled => Inner.AutoMitigationEnabled;
        public bool AutoPotionEnabled => Inner.AutoPotionEnabled;
        public bool AutoTrueNorthEnabled => Inner.AutoTrueNorthEnabled;
        public bool BurstDisabled => Inner.BurstDisabled;
        public bool AoeDisabled => Inner.AoeDisabled;
        public bool DungeonSaveBurstDisabled => Inner.DungeonSaveBurstDisabled;
        public float? DamageDashMaxRangeYalms => Inner.DamageDashMaxRangeYalms;
        public bool IsProactiveAttack => Inner.IsProactiveAttack;
        public WorldHints WorldHints => Inner.WorldHints;
        public bool HoldCasts => Inner.HoldCasts;
        public bool? HasAnyDispellableStatus => Inner.HasAnyDispellableStatus;
        public FieldWaymarkSnapshot FieldWaymarks => Inner.FieldWaymarks;
        public TargetSignSnapshot TargetSigns => Inner.TargetSigns;
        public long? NextPartyRaidBuffInMs => Inner.NextPartyRaidBuffInMs;
        public bool AnyPartyInterruptReady => Inner.AnyPartyInterruptReady;
    }

    /// <summary>v3 候选构建：受限移动/读条窗口内复用同一 GCD 优先级链纯求值并写出候选（最多 1 项，附单步可信计划）。</summary>
    public void BuildWindowGcdCandidates(ICombatFrame frame, in DecisionView view, ref CandidateWriter writer)
    {
        // 仅普通战斗循环且本帧可提交 GCD：脱战/Pull/倒计时/窗口关闭保持旧路径；非受限帧不产出候选（继续旧 blackmage-gcd）。
        if (frame.Encounter.InCombat != true || frame.IsProactiveAttack || !frame.ExecutionWindow.CanSubmitGcd)
            return;
        if (!TryEvaluatePureGcd(frame, in view, allowClosedWindow: false, out var result, out var castConstrained, out _))
            return;
        if (!castConstrained || result.Outcome != ResolverOutcome.Execute)
            return;
        var hasPlan = TryBuildGcdPlan(frame, result.Intent, out var plan);
        writer.TryAdd(1, result.Intent, hasPlan ? plan : (PlannedGcdPlan?)null);
    }

    /// <summary>v3 受理通知：仅记录获选候选已被游戏受理（保留替换后的实际动作与目标）；不写效果窗口，不写承诺。</summary>
    public void OnWindowGcdCandidateAccepted(in AcceptedCandidate accepted)
    {
        var actualKey = BlackMageTracker.KeyForActionId(accepted.ActualId);
        var wasInstant = false;
        if (accepted.Plan is { Count: > 0 } plan && plan.TryGetStep(0, out var step))
            wasInstant = step.CastTimeMs == 0;
        _tracker.RecordWindowCandidateAccepted(in accepted, actualKey, wasInstant);
    }

    /// <summary>
    /// v3 纯前瞻：下一发硬读条停步预告（纯计划、最长 500ms、不产生动作/不写状态/不写承诺）。
    /// 仅在普通战斗、GCD 剩余 ≤ 500ms（含排队窗关闭）、下一发决策为当前目标的可信读条 GCD 时输出；
    /// 瞬发/无决策/读条未知/非当前目标返回空计划，不凭空推断（受限移动窗口下规则自然选瞬发，不会误发硬读条预告）。
    /// </summary>
    public OutlookPlan BuildOutlook(ICombatFrame frame, in DecisionView view)
    {
        if (frame.Encounter.InCombat != true || frame.IsProactiveAttack)
            return default;
        var remainingMs = Math.Max(0L, frame.ExecutionWindow.GcdRemainingMs ?? 0L);
        if (remainingMs > OutlookPlan.MaxHorizonMs)
            return default;
        if (!TryEvaluatePureGcd(frame, in view, allowClosedWindow: true, out var result, out _, out _))
            return default;
        if (result.Outcome != ResolverOutcome.Execute)
            return default;
        if (!TryState(frame, out var level, out var gauge))
            return default;

        var intent = result.Intent;
        var currentTarget = frame.CurrentTarget.ObjectId ?? 0UL;
        if (intent.Target.Kind == ActionTargetKind.ObjectId && currentTarget != 0UL && intent.Target.Value == currentTarget)
            intent = intent with { Target = ActionTarget.CurrentTarget };
        else if (intent.Target.Kind != ActionTargetKind.CurrentTarget)
            return default; // 只预告当前目标；自身/其他目标不发，避免与宿主按当前目标校验冲突或误导停步。

        if (!TryResolveIntentCastMs(frame, level, in gauge, intent.ActionKey, out var castMs) || castMs <= 0)
            return default; // 瞬发或读条时长未知：不伪造停步预告。

        var startOffset = (int)Math.Min(remainingMs, OutlookPlan.MaxHorizonMs);
        var step = BuildGcdStep(intent, castMs, startOffset);
        return new OutlookPlan
        {
            HorizonMs = OutlookPlan.MaxHorizonMs,
            Gcd = PlannedGcdPlan.Create([step]),
        };
    }

    /// <summary>纯求值：与 <c>Gcd</c> 相同的建议选敌 + 优先级链，但不写追踪器、不发布承诺；<paramref name="allowClosedWindow"/> 用于排队窗关闭时的纯前瞻。</summary>
    private bool TryEvaluatePureGcd(
        ICombatFrame frame,
        in DecisionView view,
        bool allowClosedWindow,
        out ResolverResult result,
        out bool castConstrained,
        out string? matchedRuleId)
    {
        result = ResolverResult.NoDecision;
        castConstrained = false;
        matchedRuleId = null;
        if (!TryState(frame, out var level, out var gauge))
            return false;
        var evalFrame = frame;
        var usingOpenWindowView = false;
        // 纯前瞻可在排队窗关闭时求下一发：用预分配包装视图仅替换只读 CanSubmitGcd，避免装箱 CombatFrame；非 CombatFrame 实现保持原门控。
        if (allowClosedWindow && !frame.ExecutionWindow.CanSubmitGcd && frame is CombatFrame)
        {
            _openWindowFrameView.Bind(frame);
            evalFrame = _openWindowFrameView;
            usingOpenWindowView = true;
        }
        if (!evalFrame.ExecutionWindow.CanSubmitGcd)
        {
            if (usingOpenWindowView)
                _openWindowFrameView.Reset();
            return false;
        }

        _timeline.Refresh(_timelineSource);
        _decisionViewContext.Bind(in view);
        try
        {
            var snapshot = _tracker.CaptureSnapshot(evalFrame);
            var probe = new BlackMageContext(
                evalFrame,
                _decisionViewContext,
                this,
                _timeline,
                level,
                in gauge,
                GcdEvalMode.Execute,
                ignoreWorldMaxCastTime: false,
                isOgcd: false,
                aimedAt: null,
                circleHits: null,
                in snapshot);
            castConstrained = probe.CastConstrained;

            var adviceState = new AdviceEvalState(this, _decisionViewContext, ActionKind.Gcd);
            result = AoeTargetingHelper.TryResolveAdvice(
                    evalFrame,
                    AttackRange,
                    in adviceState,
                    EvaluateAdviceCandidate,
                    out var suggested,
                    out matchedRuleId)
                ? suggested
                : PickGcd(
                    evalFrame,
                    aimedAt: null,
                    circleHits: null,
                    GcdEvalMode.Execute,
                    _decisionViewContext,
                    ignoreWorldMaxCastTime: false,
                    out matchedRuleId);
            return true;
        }
        finally
        {
            _decisionViewContext.Reset();
            if (usingOpenWindowView)
                _openWindowFrameView.Reset();
        }
    }

    private bool TryBuildGcdPlan(ICombatFrame frame, ActionIntent intent, out PlannedGcdPlan plan)
    {
        plan = default;
        if (!TryState(frame, out var level, out var gauge))
            return false;
        if (!TryResolveIntentCastMs(frame, level, in gauge, intent.ActionKey, out var castMs))
            return false;
        plan = PlannedGcdPlan.Create([BuildGcdStep(intent, castMs, startOffsetMs: 0)]);
        return true;
    }

    /// <summary>构造单步可信计划：CastTimeMs=0 表示本帧瞬发（受理后据此建立待生效窗口），未知读条不伪造为 0。</summary>
    private static PlannedGcdStep BuildGcdStep(ActionIntent intent, long castMs, int startOffsetMs) => new()
    {
        ActionKey = intent.ActionKey,
        Target = intent.Target,
        StartOffsetMs = startOffsetMs,
        EffectOffsetMs = (int)Math.Min(int.MaxValue, startOffsetMs + castMs),
        CastTimeMs = (int)Math.Min(int.MaxValue, castMs),
        PositionLockMs = 0,
        RangeYalms = 0f,
    };

    /// <summary>解析下一发 GCD 的读条毫秒：瞬发恒为 0；硬读条按当前元素半读条规则换算；时长为未知时返回 false（不伪造 0）。</summary>
    private bool TryResolveIntentCastMs(ICombatFrame frame, byte level, in BlackMageGauge gauge, ActionCatalogKey key, out long castMs)
    {
        castMs = 0;
        if (!Catalog.TryGetEntry(key, out var entry))
            return false;
        var buffs = GetPlayerBuffMask(frame);
        var instantReady = (buffs & (BuffSwiftcast | BuffTriplecast)) != 0;
        var firestarter = (buffs & BuffFirestarter) != 0;
        var thunderhead = (buffs & BuffThunderhead) != 0;
        if (instantReady || (key == FireIII.Key && firestarter))
            return true;
        if (BlackMageContext.IsKnownInstantSpell(entry, level, thunderhead, firestarter))
            return true;
        var baseCastMs = FrameQuery.Action(frame, key)?.CastTimeMs;
        if (baseCastMs is not > 0)
            return false;
        castMs = BlackMageContext.ResolveEffectiveCastTimeMs(frame, level, in gauge, entry, instantReady, firestarter, thunderhead);
        return castMs > 0;
    }
}
