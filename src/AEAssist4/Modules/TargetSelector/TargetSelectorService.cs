using System.Runtime.InteropServices;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Log;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Modules;
using AEAssist4.Mechanics;

namespace AEAssist4.TargetSelector;

// 按战斗帧评估 AoE 建议，按用户设置自动切换或清除硬目标。
[Service(typeof(ICombatFrameTargetSelector))]
internal sealed class TargetSelectorService(
    Configuration configuration,
    IMemApiTarget targets,
    IEnumerable<IDutyTargetRule> dutyRules,
    CombatTimelineService? timeline = null,
    StatusDamageGate? statusDamageGate = null,
    MechanicsWorldHintsChannel? mechanicsHints = null,
    IMechanicPriorityTargetSource? priorityTargetSource = null,
    BuiltInDutyTargetRuleCatalog? builtInCatalog = null) : ICombatFrameTargetSelector
{
    private const long EvaluationIntervalMs = 150;
    private const float RequestedTargetMaxRangeYalms = 30f;
    private const float SelectionRangeYalms = 30f;

    private readonly Func<ulong, uint, bool> _canAttackUnflaggedBattleNpc = targets.CanAttackUnflaggedBattleNpc;
    private readonly EnemyTargetRanker _ranker = new(MergeDutyRules(dutyRules, builtInCatalog?.Rules), targets.CanAttackUnflaggedBattleNpc);
    private readonly TargetExclusionState _exclusions = new();
    private readonly TargetOwnershipTracker _ownership = new();
    private (ulong? ObjectId, bool Ready) _lastExclusiveTargetState;
    private ulong _lastPriorityTargetsFingerprint;
    private (bool AutoSelectEnabled, bool PrioritizeAttackMarkers, TargetSelectorPriority Priority,
        ushort? ActiveFateId, bool InDeepDungeon, bool AllowUnengagedInDeepDungeon, bool WaitingForDuty,
        bool TimelineSuspended, bool ExternalSuspended, TimelineTargetPriority TimelinePriority,
        TimelineTargetSwitchPolicy TimelineSwitchPolicy, float TimelineSwitchMaxRangeYalms,
        bool AttackEnemiesWhileTargetingAlly, bool ScriptedTargetsOnly) _strategy;
    private long _nextEvaluationAtMs;
    private (bool Available, long Epoch) _aoeProvider;
    private AoeTargetingDecision _aoeDecision;
    private int _aoeHostileCount;

    // 时间轴受控选敌覆写状态（阶段切换清理 phaseBound，脱战/卸载全部清零）。
    private TimelineSchedule? _explicitTimelineSchedule;
    private bool _timelineAutoTargetSuspended;
    private bool _timelineAutoTargetSuspendPhaseBound;
    private bool _externalAutoTargetSuspended;
    private TimelineTargetPriority _timelinePriorityOverride = TimelineTargetPriority.Default;
    private bool _timelinePriorityPhaseBound;
    private ulong _timelineRequestedTargetId;
    private long _timelineRequestedTargetExpiresAtMs;
    private TimelineTargetSwitchPolicy _timelineSwitchPolicy = TimelineTargetSwitchPolicy.Default;
    private float _timelineSwitchMaxRangeYalms;
    private bool _timelineSwitchPolicyPhaseBound;
    private bool _lastSwitchTriggeredByDutyRule;
    private string? _lastSwitchDutyRuleNameKey;
    private SmartTargetScene? _lastScene;

    public ulong PendingForcedTargetId { get; private set; }
    public bool LastSwitchTriggeredByDutyRule => _lastSwitchTriggeredByDutyRule;
    public string? LastSwitchDutyRuleNameKey => _lastSwitchDutyRuleNameKey;
    public bool LastSelectionIsVirtualTarget => _ownership.LastSelectionIsVirtualTarget;
    public bool IsExternalAutoTargetSuspended => _externalAutoTargetSuspended;
    public TargetSelectorRuntimeState RuntimeState => new(
        _externalAutoTargetSuspended,
        _timelineAutoTargetSuspended,
        _lastScene?.ToString() ?? "None",
        _ownership.AutomaticTarget?.ObjectId ?? 0UL,
        _ownership.VirtualAttackTarget?.ObjectId ?? 0UL,
        _ownership.LastSelectionIsVirtualTarget,
        _lastSwitchTriggeredByDutyRule,
        _lastSwitchDutyRuleNameKey,
        _timelinePriorityOverride);

    public void InvalidateEvaluationThrottle() => _nextEvaluationAtMs = 0;

    internal static IEnumerable<IDutyTargetRule> MergeDutyRules(
        IEnumerable<IDutyTargetRule> dutyRules,
        IReadOnlyList<IDutyTargetRule>? builtInRules)
    {
        if (builtInRules is null || builtInRules.Count == 0)
            return dutyRules;

        var merged = new List<IDutyTargetRule>(builtInRules.Count);
        var seenRefs = new HashSet<IDutyTargetRule>(ReferenceEqualityComparer.Instance);
        var seenIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var rule in dutyRules)
        {
            if (seenRefs.Add(rule))
            {
                if (rule.Info is { } info && !string.IsNullOrWhiteSpace(info.Id))
                    seenIds.Add(info.Id);
                merged.Add(rule);
            }
        }
        for (var i = 0; i < builtInRules.Count; i++)
        {
            var rule = builtInRules[i];
            if (!seenRefs.Add(rule))
                continue;
            if (rule.Info is { } info && !string.IsNullOrWhiteSpace(info.Id) && !seenIds.Add(info.Id))
                continue;
            merged.Add(rule);
        }
        return merged;
    }

    /// <summary>由外部流程（如副本流程交互/转场阶段）暂缓或恢复自动切目标，不修改用户持久化配置。</summary>
    public void SetExternalSuspendAutoTarget(bool suspended)
    {
        if (_externalAutoTargetSuspended == suspended)
            return;
        _externalAutoTargetSuspended = suspended;
        _nextEvaluationAtMs = 0;
    }

    public void SetTimelineAutoTargetSuspended(bool suspended, bool phaseBound)
    {
        _timelineAutoTargetSuspended = suspended;
        _timelineAutoTargetSuspendPhaseBound = suspended && phaseBound;
        _nextEvaluationAtMs = 0;
    }

    public void SetTimelinePriorityOverride(TimelineTargetPriority priority, bool phaseBound)
    {
        _timelinePriorityOverride = Enum.IsDefined(priority) ? priority : TimelineTargetPriority.Default;
        _timelinePriorityPhaseBound = _timelinePriorityOverride != TimelineTargetPriority.Default && phaseBound;
        _nextEvaluationAtMs = 0;
    }

    public void SetTimelineRequestedTarget(ulong entityObjectId, long expiresAtMs)
    {
        PendingForcedTargetId = 0;
        _timelineRequestedTargetId = entityObjectId;
        _timelineRequestedTargetExpiresAtMs = expiresAtMs;
        _nextEvaluationAtMs = 0;
    }

    public void SetTimelineTargetSwitchPolicy(TimelineTargetSwitchPolicy policy, float maxRangeYalms = 0f, bool phaseBound = true)
    {
        var normalizedPolicy = Enum.IsDefined(policy) ? policy : TimelineTargetSwitchPolicy.Default;
        var normalizedRange = float.IsFinite(maxRangeYalms) && maxRangeYalms > 0f ? maxRangeYalms : 0f;
        _timelineSwitchPolicy = normalizedPolicy;
        _timelineSwitchMaxRangeYalms = normalizedPolicy == TimelineTargetSwitchPolicy.Default ? 0f : normalizedRange;
        _timelineSwitchPolicyPhaseBound = _timelineSwitchPolicy != TimelineTargetSwitchPolicy.Default && phaseBound;
        _nextEvaluationAtMs = 0;
    }

    public void ClearTimelinePhaseBoundOverrides()
    {
        if (_timelineAutoTargetSuspendPhaseBound)
        {
            _timelineAutoTargetSuspended = false;
            _timelineAutoTargetSuspendPhaseBound = false;
        }
        if (_timelinePriorityPhaseBound)
        {
            _timelinePriorityOverride = TimelineTargetPriority.Default;
            _timelinePriorityPhaseBound = false;
        }
        if (_timelineSwitchPolicyPhaseBound)
        {
            _timelineSwitchPolicy = TimelineTargetSwitchPolicy.Default;
            _timelineSwitchMaxRangeYalms = 0f;
            _timelineSwitchPolicyPhaseBound = false;
        }
        PendingForcedTargetId = 0;
        _timelineRequestedTargetId = 0;
        _timelineRequestedTargetExpiresAtMs = 0;
        _nextEvaluationAtMs = 0;
    }

    public void ClearAllTimelineOverrides()
    {
        _timelineAutoTargetSuspended = false;
        _timelineAutoTargetSuspendPhaseBound = false;
        _timelinePriorityOverride = TimelineTargetPriority.Default;
        _timelinePriorityPhaseBound = false;
        PendingForcedTargetId = 0;
        _timelineSwitchPolicy = TimelineTargetSwitchPolicy.Default;
        _timelineSwitchMaxRangeYalms = 0f;
        _timelineSwitchPolicyPhaseBound = false;
        _timelineRequestedTargetId = 0;
        _timelineRequestedTargetExpiresAtMs = 0;
        _nextEvaluationAtMs = 0;
    }

    public void SetTimelineSchedule(TimelineSchedule? schedule)
    {
        _explicitTimelineSchedule = schedule;
        _nextEvaluationAtMs = 0;
    }

    public void OnSelectionSkipped()
    {
        PendingForcedTargetId = 0;
        _ownership.ClearLastHardEnemy();
    }

    public bool IsDamageExcluded(in CombatFrame frame, in EntitySnapshot entity) =>
        _exclusions.IsDamageExcluded(in frame, in entity, _ranker);

    public bool TrySelectTarget(in CombatFrame frame, out ulong selectedObjectId) =>
        TrySelectTarget(frame, null, 0, out selectedObjectId, out _);

    public bool TrySelectTarget(in CombatFrame frame, IAoeTargetingProvider? aoe, long epoch, out ulong selectedObjectId,
        out AoeTargetingDecision aoeDecision)
    {
        selectedObjectId = 0;
        aoeDecision = default;
        _lastSwitchTriggeredByDutyRule = false;
        PendingForcedTargetId = 0;
        _lastSwitchDutyRuleNameKey = null;
        _ownership.BeginFrame();

        // Stage 1: 无条件校验前提、同步作用域并刷新/清空排除集（永不被早退或 KeepCurrentTarget 跳过）。
        if (!TryPrepareScopeAndExclusions(in frame, aoe, out var ctx, out var exclusionRefresh))
            return false;

        // Stage 2: 更新真实硬目标观测、手动锁定快照与友方目标下的虚拟敌对目标。
        var evalFrame = UpdateOwnershipAndVirtualFrame(in frame, in ctx, out var useVirtualTarget, out var current,
            out var isNewPriorityTargetSinceManual, out var priorityTargetsChanged);

        if (ctx.WaitingForDuty && !SmartTargetContext.IsFieldTreasureHuntArea(frame))
        {
            _ownership.ClearVirtualTarget();
            ResetEvaluationCache(ctx.Now);
            _lastScene = null;
            return false;
        }

        if (!ctx.Settings.Enabled)
            _ownership.ClearAutomaticTarget();

        SyncProviderAndStrategy(in ctx, epoch);

        var hasActiveRequestedTarget = _timelineRequestedTargetId != 0 && ctx.Now < _timelineRequestedTargetExpiresAtMs;
        if (_timelineRequestedTargetId != 0 && !hasActiveRequestedTarget)
        {
            _timelineRequestedTargetId = 0;
            _timelineRequestedTargetExpiresAtMs = 0;
        }

        var lockedTargetReplacementRule = ResolveLockedTargetReplacementRule(in evalFrame, in ctx);
        var currentState = EvaluateCurrentTargetState(in evalFrame, in ctx, current, hasActiveRequestedTarget,
            out var requestedEntity, out var eligibleRequest, out var effectiveMaxRange);

        // Stage 3: 处理 KeepCurrentTarget、机制多槽优先目标与时间轴显式请求目标。
        if (TryResolveHighPriorityOverride(
                in evalFrame, in ctx, current, useVirtualTarget, isNewPriorityTargetSinceManual,
                lockedTargetReplacementRule, in currentState, in requestedEntity, eligibleRequest, effectiveMaxRange,
                out var blockRankerSwitch, out var handled, out var overrideSelected, out selectedObjectId))
        {
            return overrideSelected;
        }

        if (handled)
            return false;

        // Stage 4: 检查 0ms 直通与 150ms 节流，调用分层选敌排序器。
        var ranked = EvaluateRankerWithThrottle(
            in evalFrame, in ctx, aoe, epoch, current, useVirtualTarget, in exclusionRefresh,
            priorityTargetsChanged, lockedTargetReplacementRule, in currentState,
            out var triggeredDutyRule, out aoeDecision, out var throttled, out var automaticTargetDisengaged, out var sceneContext);
        if (throttled)
            return useVirtualTarget && _ownership.TryReturnVirtualTarget(in evalFrame, _exclusions, _ranker, out selectedObjectId);

        // Stage 5: 应用 LazyTurret 保护、提交目标或释放已失效的自动目标。
        return CommitOrClearSelection(
            in evalFrame, in ctx, current, useVirtualTarget, blockRankerSwitch, lockedTargetReplacementRule,
            eligibleRequest, in currentState, effectiveMaxRange, automaticTargetDisengaged, sceneContext,
            ranked, triggeredDutyRule, in aoeDecision, out selectedObjectId);
    }

    private bool TryPrepareScopeAndExclusions(
        in CombatFrame frame,
        IAoeTargetingProvider? aoe,
        out SelectorFrameContext ctx,
        out TargetExclusionRefreshResult exclusionRefresh)
    {
        ctx = default;
        exclusionRefresh = default;

        var inDeepDungeon = frame.Encounter.InDeepDungeon == true;
        var waitingForDuty = frame.Encounter.IsDutyStarted == false && !inDeepDungeon;
        var activePrioritySource = priorityTargetSource ?? ((object?)mechanicsHints as IMechanicPriorityTargetSource);
        var scriptedTargetsOnly = !inDeepDungeon && frame.Encounter.DutyMode != CombatDutyMode.Casual
            && (frame.Encounter.IsHighEndDuty == true || frame.Encounter.DutyMode == CombatDutyMode.HighEnd
                || activePrioritySource?.IsHighEndDuty(frame.Header.TerritoryId, frame.Encounter.ContentId) == true);
        if (_ranker.BindScriptRules(frame.Header.TerritoryId, frame.Encounter.ContentId,
                scriptedTargetsOnly ? activePrioritySource?.GetTargetBlueprint(frame.Header.TerritoryId) : null))
            _nextEvaluationAtMs = 0;

        var canScoreAoe = !waitingForDuty && aoe is not null && EnemyTargetRanker.CanScoreAoe(frame);
        if (configuration.TargetSelector is not { } settings
            || (!settings.Enabled && !canScoreAoe)
            || frame.Header.TerritoryId == 0
            || frame.Player.IsDead == true
            || scriptedTargetsOnly && frame.Encounter.DutyState == DutyState.Complete
            || frame.Encounter.IsPvp != false
            || TargetSelection.PhaseOf(frame) == TargetSelectionPhase.Countdown)
        {
            ResetAllState();
            return false;
        }

        var scope = (frame.Header.TerritoryId, frame.Header.RuntimeSessionId, frame.Player.ObjectId);
        var now = frame.Header.SampledAtMs;
        if (_ownership.SyncScope(scope, frame.CurrentTarget.ObjectId, now, out var hadPreviousScope))
        {
            _exclusions.ClearAll();
            if (hadPreviousScope)
            {
                _timelineRequestedTargetId = 0;
                _timelineRequestedTargetExpiresAtMs = 0;
            }
            _lastExclusiveTargetState = default;
            _lastPriorityTargetsFingerprint = 0UL;
            ResetEvaluationCache(now);
        }

        var directionalParries = activePrioritySource is not null ? activePrioritySource.DirectionalParries : default;
        exclusionRefresh = _exclusions.Refresh(
            in frame, settings, _ranker, statusDamageGate, mechanicsHints, activePrioritySource, directionalParries, now);

        if (activePrioritySource?.SuppressActions == true)
        {
            _ownership.ClearTransientEnemy();
            return false;
        }

        var timelineTargets = (_explicitTimelineSchedule ?? timeline?.Current)?.Targets;
        ctx = new SelectorFrameContext(
            settings,
            activePrioritySource,
            directionalParries,
            timelineTargets,
            inDeepDungeon,
            waitingForDuty,
            scriptedTargetsOnly,
            canScoreAoe,
            (frame.Encounter.InCombat ?? frame.Player.InCombat) == true,
            frame.Encounter.ActiveFateId,
            now);
        return true;
    }

    private CombatFrame UpdateOwnershipAndVirtualFrame(
        in CombatFrame frame,
        in SelectorFrameContext ctx,
        out bool useVirtualTarget,
        out ulong? current,
        out bool isNewPriorityTargetSinceManual,
        out bool priorityTargetsChanged)
    {
        ReadOnlySpan<PriorityTargetSpec> prioritySpecs = ReadPrioritySpecs(in ctx, out var fallbackSpec, out var priorityFingerprint);
        useVirtualTarget = _ownership.UpdateOwnershipAndVirtualTarget(
            in frame,
            ctx.Settings,
            _ranker,
            _exclusions,
            ctx.ScriptedTargetsOnly,
            ctx.InCombat,
            frame.CurrentTarget.ObjectId,
            ctx.Now,
            prioritySpecs,
            ctx.TimelineTargets,
            _canAttackUnflaggedBattleNpc,
            out var resetThrottle,
            out current);
        if (resetThrottle)
            ResetEvaluationCache(ctx.Now);

        priorityTargetsChanged = priorityFingerprint != _lastPriorityTargetsFingerprint;
        _lastPriorityTargetsFingerprint = priorityFingerprint;
        isNewPriorityTargetSinceManual = _ownership.HasNewPriorityTargetSinceManual(prioritySpecs);

        _ = fallbackSpec; // keep stack slot alive for ReadOnlySpan
        return useVirtualTarget
            ? frame with
            {
                CurrentTarget = new CurrentTargetSnapshot(current),
                Player = frame.Player with { CurrentTargetObjectId = current }
            }
            : frame;
    }

    private ReadOnlySpan<PriorityTargetSpec> ReadPrioritySpecs(
        in SelectorFrameContext ctx,
        out PriorityTargetSpec fallbackSpec,
        out ulong priorityFingerprint)
    {
        fallbackSpec = default;
        priorityFingerprint = 0UL;
        if (!ctx.Settings.Enabled)
            return default;

        if (ctx.ActivePrioritySource is { PriorityTargetCount: > 0 })
        {
            priorityFingerprint = ctx.ActivePrioritySource.PriorityTargetsFingerprint;
            return ctx.ActivePrioritySource.PriorityTargets;
        }

        if (mechanicsHints?.LatestPriorityTarget is { } spec)
        {
            fallbackSpec = spec;
            priorityFingerprint = EncounterMechanicSink.ComputeSinglePriorityTargetFingerprint(in fallbackSpec);
            return MemoryMarshal.CreateReadOnlySpan(ref fallbackSpec, 1);
        }

        return default;
    }

    private void SyncProviderAndStrategy(in SelectorFrameContext ctx, long epoch)
    {
        var provider = (ctx.CanScoreAoe, ctx.CanScoreAoe ? epoch : 0);
        var allowUnengaged = ctx.InDeepDungeon && ctx.Settings.AllowUnengagedInDeepDungeon;
        var strategy = (ctx.Settings.Enabled, ctx.Settings.PrioritizeAttackMarkers, ctx.Settings.Priority,
            ctx.ActiveFateId, ctx.InDeepDungeon, allowUnengaged, ctx.WaitingForDuty,
            _timelineAutoTargetSuspended, _externalAutoTargetSuspended, _timelinePriorityOverride,
            _timelineSwitchPolicy, _timelineSwitchMaxRangeYalms, ctx.Settings.AttackEnemiesWhileTargetingAlly, ctx.ScriptedTargetsOnly);
        if (provider != _aoeProvider || strategy != _strategy)
        {
            _aoeProvider = provider;
            _strategy = strategy;
            ResetEvaluationCache(ctx.Now);
        }
    }

    private IDutyTargetRule? ResolveLockedTargetReplacementRule(in CombatFrame evalFrame, in SelectorFrameContext ctx)
    {
        var keepCurrentHardTarget = ctx.Settings.KeepCurrentTarget && evalFrame.CurrentTarget.ObjectId is > 0;
        if (!keepCurrentHardTarget || !ctx.Settings.Enabled || !ctx.InCombat
            || ctx.Now < _ownership.PreserveCurrentUntilMs
            || _timelineAutoTargetSuspended || _externalAutoTargetSuspended
            || ctx.ActivePrioritySource?.ForbidAllTargets == true
            || mechanicsHints is { IsMechanicsSolverActive: true, ForbidAllTargets: true })
        {
            return null;
        }

        return _ranker.GetLockedTargetReplacementRule(in evalFrame);
    }

    private CurrentTargetEvaluation EvaluateCurrentTargetState(
        in CombatFrame evalFrame,
        in SelectorFrameContext ctx,
        ulong? current,
        bool hasActiveRequestedTarget,
        out EntitySnapshot requestedEntity,
        out bool eligibleRequest,
        out float effectiveMaxRange)
    {
        var switchPolicy = _timelineSwitchPolicy;
        var gazeActive = evalFrame.WorldHints.ForbiddenDirectionsActive
            || (ctx.ActivePrioritySource?.ForbiddenDirectionsActive ?? false);
        var currentId = current ?? 0UL;
        var (_, currentInvalidOrUndamageable, currentParryBlocked) =
            InspectCurrentTarget(in evalFrame, current, ctx.DirectionalParries);

        requestedEntity = default;
        eligibleRequest = hasActiveRequestedTarget && ctx.Settings.Enabled
            && TargetSelection.TryFindEntity(evalFrame, _timelineRequestedTargetId, out requestedEntity)
            && IsEligibleTarget(in evalFrame, in requestedEntity)
            && (!ctx.ScriptedTargetsOnly || requestedEntity is { Category: CombatEntityCategory.Hostile, IsHostile: true }
                || _ranker.IsMechanicTargetEntity(in evalFrame, in requestedEntity))
            && !_exclusions.ParriedTargets.Contains(requestedEntity.ObjectId)
            && IsWithinRange(in evalFrame, in requestedEntity, RequestedTargetMaxRangeYalms);
        if (ctx.Settings.Enabled && hasActiveRequestedTarget && current == _timelineRequestedTargetId && !eligibleRequest)
            currentInvalidOrUndamageable = true;
        if (eligibleRequest && current != _timelineRequestedTargetId)
            PendingForcedTargetId = _timelineRequestedTargetId;

        var currentUrgentSwitch = !ctx.Settings.KeepCurrentTarget && (currentInvalidOrUndamageable || currentParryBlocked);
        var currentAliveAndEligible = current is > 0
            && !currentInvalidOrUndamageable
            && !currentParryBlocked
            && IsCurrentTargetAliveAndEligible(in evalFrame, currentId, 0f);
        _ownership.ClearManualSelectedIfStale(currentId, currentAliveAndEligible);

        var deferSwitchForCast = switchPolicy is TimelineTargetSwitchPolicy.WaitCastEnd or TimelineTargetSwitchPolicy.LazyTurret
            && evalFrame.Player.IsCasting == true
            && currentAliveAndEligible;
        var gazeDefer = switchPolicy is TimelineTargetSwitchPolicy.WaitCastEnd or TimelineTargetSwitchPolicy.LazyTurret
            && gazeActive
            && currentAliveAndEligible;
        effectiveMaxRange = _timelineSwitchMaxRangeYalms > 0f
            ? MathF.Min(SelectionRangeYalms, _timelineSwitchMaxRangeYalms)
            : SelectionRangeYalms;

        return new CurrentTargetEvaluation(
            currentId,
            gazeActive,
            currentInvalidOrUndamageable,
            currentParryBlocked,
            currentUrgentSwitch,
            currentAliveAndEligible,
            deferSwitchForCast,
            gazeDefer,
            deferSwitchForCast || gazeDefer);
    }

    private bool TryResolveHighPriorityOverride(
        in CombatFrame evalFrame,
        in SelectorFrameContext ctx,
        ulong? current,
        bool useVirtualTarget,
        bool isNewPriorityTargetSinceManual,
        IDutyTargetRule? lockedTargetReplacementRule,
        in CurrentTargetEvaluation state,
        in EntitySnapshot requestedEntity,
        bool eligibleRequest,
        float effectiveMaxRange,
        out bool blockRankerSwitch,
        out bool handledWithoutSwitch,
        out bool committed,
        out ulong selectedObjectId)
    {
        blockRankerSwitch = false;
        handledWithoutSwitch = false;
        committed = false;
        selectedObjectId = 0;

        var keepCurrentHardTarget = ctx.Settings.KeepCurrentTarget && current is > 0;
        var prioritySpecs = ReadPrioritySpecs(in ctx, out var fallbackSpec, out _);
        _ = fallbackSpec;

        if (keepCurrentHardTarget && lockedTargetReplacementRule is null && !ctx.CanScoreAoe && !eligibleRequest)
        {
            if (!prioritySpecs.IsEmpty
                && TryResolveBestPriorityTarget(in evalFrame, prioritySpecs, ctx.DirectionalParries, out var spec, out var target))
                PublishPriorityHint(current, in spec, in target);
            if (ctx.Settings.Enabled && _ranker.GetExclusiveTarget(evalFrame) is { } exclusive)
                PublishExclusiveHint(in evalFrame, current, exclusive);
            committed = useVirtualTarget && _ownership.TryReturnVirtualTarget(in evalFrame, _exclusions, _ranker, out selectedObjectId);
            handledWithoutSwitch = !committed;
            return committed;
        }

        if (lockedTargetReplacementRule is null && !prioritySpecs.IsEmpty
            && TryResolveBestPriorityTarget(in evalFrame, prioritySpecs, ctx.DirectionalParries, out var prioritySpec, out var priorityEntity))
        {
            var priority = prioritySpec.Priority;
            var onPriorityTarget = current == priorityEntity.ObjectId;
            PublishPriorityHint(current, in prioritySpec, in priorityEntity);
            var manualHoldAllowsPriority = ctx.Now >= _ownership.PreserveCurrentUntilMs
                || isNewPriorityTargetSinceManual
                || state.InvalidOrUndamageable
                || state.ParryBlocked;

            var allowed = priority >= 1000
                || (priority > 0 && (priority >= 100 || (!_timelineAutoTargetSuspended && !_externalAutoTargetSuspended)))
                || (priority <= 0 && !_timelineAutoTargetSuspended && !_externalAutoTargetSuspended);
            if (allowed)
            {
                var deferred = priority >= 1000
                    ? state.GazeActive && state.AliveAndEligible && (evalFrame.WorldHints.MaxCastTimeMs != 0 || !evalFrame.HoldCasts)
                    : priority > 0
                        ? state.DeferSwitchForCast || (priority >= 100 && evalFrame.Player.IsCasting == true && state.AliveAndEligible) || state.GazeDefer
                        : state.DeferNormalSwitch;
                var canCommit = !onPriorityTarget && !deferred && !keepCurrentHardTarget
                    && (priority >= 1000
                        || (priority > 0 && manualHoldAllowsPriority)
                        || (priority <= 0 && manualHoldAllowsPriority
                            && IsWithinRange(in evalFrame, in priorityEntity, effectiveMaxRange)
                            && !(_timelineSwitchPolicy == TimelineTargetSwitchPolicy.LazyTurret
                                && state.AliveAndEligible
                                && IsCurrentTargetAliveAndEligible(in evalFrame, state.CurrentId, effectiveMaxRange))));

                if (canCommit)
                {
                    if (useVirtualTarget)
                    {
                        committed = TryCommitVirtualTarget(in priorityEntity, current, ctx.Now, "virtual_mechanics_priority", out selectedObjectId);
                        return committed;
                    }
                    if (TryCommitPriorityTarget(in priorityEntity, current, ctx.Now, priority, out selectedObjectId))
                    {
                        committed = true;
                        return true;
                    }
                    blockRankerSwitch = true;
                }
                else
                {
                    if (deferred)
                        _nextEvaluationAtMs = ctx.Now;
                    if (priority > 0 || onPriorityTarget || deferred || keepCurrentHardTarget)
                    {
                        blockRankerSwitch = true;
                        if (!ctx.CanScoreAoe)
                        {
                            committed = useVirtualTarget && _ownership.TryReturnVirtualTarget(in evalFrame, _exclusions, _ranker, out selectedObjectId);
                            handledWithoutSwitch = !committed;
                            return committed;
                        }
                    }
                }
            }
        }

        if (lockedTargetReplacementRule is null && !blockRankerSwitch && eligibleRequest && ctx.Now >= _ownership.PreserveCurrentUntilMs)
        {
            if (current == _timelineRequestedTargetId || state.DeferNormalSwitch || keepCurrentHardTarget)
            {
                if (state.DeferNormalSwitch)
                    _nextEvaluationAtMs = ctx.Now;
                if (!ctx.CanScoreAoe)
                {
                    committed = useVirtualTarget && _ownership.TryReturnVirtualTarget(in evalFrame, _exclusions, _ranker, out selectedObjectId);
                    handledWithoutSwitch = !committed;
                    return committed;
                }
            }
            else if (useVirtualTarget)
            {
                committed = TryCommitVirtualTarget(in requestedEntity, current, ctx.Now, "virtual_timeline_request", out selectedObjectId);
                return committed;
            }
            else if (TryCommitTimelineRequestedTarget(in requestedEntity, current, ctx.Now, out selectedObjectId))
            {
                committed = true;
                return true;
            }
        }

        return false;
    }

    private EntitySnapshot? EvaluateRankerWithThrottle(
        in CombatFrame evalFrame,
        in SelectorFrameContext ctx,
        IAoeTargetingProvider? aoe,
        long epoch,
        ulong? current,
        bool useVirtualTarget,
        in TargetExclusionRefreshResult exclusionRefresh,
        bool priorityTargetsChanged,
        IDutyTargetRule? lockedTargetReplacementRule,
        in CurrentTargetEvaluation state,
        out IDutyTargetRule? triggeredDutyRule,
        out AoeTargetingDecision aoeDecision,
        out bool throttled,
        out bool automaticTargetDisengaged,
        out SmartTargetContext sceneContext)
    {
        triggeredDutyRule = null;
        aoeDecision = default;
        throttled = false;
        sceneContext = default!;

        var allowUnengaged = ctx.InDeepDungeon && ctx.Settings.AllowUnengagedInDeepDungeon;
        var currentBlocked = !ctx.Settings.KeepCurrentTarget && current is > 0 && _exclusions.BlockedTargets.Contains(state.CurrentId);
        var aoeTargetBlocked = _aoeDecision.IsValid && _exclusions.BlockedTargets.Contains(_aoeDecision.ObjectId);
        var trackedTarget = useVirtualTarget ? _ownership.VirtualAttackTarget : _ownership.AutomaticTarget;
        automaticTargetDisengaged = ctx.InDeepDungeon && !ctx.Settings.KeepCurrentTarget
            && trackedTarget is { } tracked && tracked.ObjectId == current
            && !CanKeepDeepDungeonTarget(evalFrame, tracked.ObjectId, allowUnengaged);
        var liveHostileCount = ctx.CanScoreAoe ? CountLiveHostileEntities(evalFrame.Entities.Span) : 0;
        var aoeDecisionStale = _aoeDecision.IsValid
            && (liveHostileCount < _aoeHostileCount
                || liveHostileCount <= 1
                || !IsCachedAoeActionReady(evalFrame, _aoeDecision.ActionKey));
        var exclusiveTargetId = ctx.Settings.Enabled ? _ranker.GetExclusiveTarget(evalFrame) : null;
        var exclusiveTargetReady = exclusiveTargetId is { } reqId
            && TargetSelection.TryFindEntity(evalFrame, reqId, out var reqEntity)
            && reqEntity.IsDead == false
            && reqEntity.CurrentHp is not (0 or 1)
            && reqEntity.IsTargetable == true;
        if (exclusiveTargetReady && exclusiveTargetId is { } forcedId)
            PublishExclusiveHint(in evalFrame, current, forcedId);
        var exclusiveTargetState = (exclusiveTargetId, exclusiveTargetReady);
        var exclusiveTargetChanged = exclusiveTargetState != _lastExclusiveTargetState;
        _lastExclusiveTargetState = exclusiveTargetState;

        var bypassThrottle = _ranker.RefreshScriptTargets(in evalFrame)
            || exclusionRefresh.ExclusionsChanged
            || exclusionRefresh.BlockedChanged
            || exclusionRefresh.ParriedChanged
            || exclusiveTargetChanged
            || priorityTargetsChanged
            || state.UrgentSwitch
            || currentBlocked
            || aoeTargetBlocked
            || automaticTargetDisengaged
            || aoeDecisionStale;
        if (!bypassThrottle && ctx.Now < _nextEvaluationAtMs
            && (!_aoeDecision.IsValid
                || (!ctx.InDeepDungeon || IsEngaged(evalFrame, _aoeDecision.ObjectId))
                    && _ranker.IsAllowedByDuty(evalFrame, _aoeDecision.ObjectId)))
        {
            if (_aoeDecision.IsValid && TargetSelection.Admit(evalFrame, _aoeDecision.ObjectId) == TargetAdmission.Admitted)
                aoeDecision = _aoeDecision;
            throttled = true;
            return null;
        }

        _nextEvaluationAtMs = ctx.Now + EvaluationIntervalMs;
        _aoeDecision = default;
        _aoeHostileCount = 0;
        sceneContext = SmartTargetContext.Resolve(evalFrame);
        _lastScene = sceneContext.Scene;
        var priorityOverride = ctx.ScriptedTargetsOnly && ctx.TimelineTargets is { Count: > 0 }
            ? null
            : MapTimelinePriority(_timelinePriorityOverride);
        var preserveManualTarget = ctx.Now < _ownership.PreserveCurrentUntilMs && !state.UrgentSwitch;
        var hasNewTimelineFocus = _ownership.HasNewTimelineFocusSinceManual(ctx.TimelineTargets, evalFrame.Encounter.CombatElapsedMs);
        var suppressTimelineFocusOverride = _ownership.ManualSelectedTargetId != 0UL
            && _ownership.ManualSelectedTargetId == state.CurrentId
            && state.AliveAndEligible
            && !hasNewTimelineFocus;

        var request = new TargetRankRequest(in evalFrame, ctx.Settings, preserveManualTarget)
        {
            AoeProvider = ctx.CanScoreAoe ? aoe : null,
            Epoch = epoch,
            ExcludedTargets = _exclusions.ExcludedTargets,
            TargetingContext = sceneContext,
            TreasureHuntOnly = ctx.WaitingForDuty,
            AutomaticTargetId = trackedTarget?.ObjectId,
            TimelineTargets = ctx.TimelineTargets,
            PriorityOverride = priorityOverride,
            BlockedTargets = _exclusions.BlockedTargets,
            ParriedTargets = _exclusions.HasParriedTargets ? _exclusions.ParriedTargets : null,
            PreferredTargets = _exclusions.PreferredTargets.Count > 0 ? _exclusions.PreferredTargets : null,
            SuppressTimelineFocusOverride = suppressTimelineFocusOverride,
            LockedTargetReplacementRule = lockedTargetReplacementRule,
            ScriptedTargetsOnly = ctx.ScriptedTargetsOnly,
            AllowBossAcquisition = current is not > 0 || state.UrgentSwitch
        };
        var ranked = _ranker.Pick(in request, out aoeDecision, out triggeredDutyRule);
        _aoeDecision = aoeDecision;
        _aoeHostileCount = aoeDecision.IsValid ? liveHostileCount : 0;
        return ranked;
    }

    private bool CommitOrClearSelection(
        in CombatFrame evalFrame,
        in SelectorFrameContext ctx,
        ulong? current,
        bool useVirtualTarget,
        bool blockRankerSwitch,
        IDutyTargetRule? lockedTargetReplacementRule,
        bool eligibleRequest,
        in CurrentTargetEvaluation state,
        float effectiveMaxRange,
        bool automaticTargetDisengaged,
        SmartTargetContext context,
        EntitySnapshot? ranked,
        IDutyTargetRule? triggeredDutyRule,
        in AoeTargetingDecision aoeDecision,
        out ulong selectedObjectId)
    {
        selectedObjectId = 0;
        if (!ctx.Settings.Enabled || _timelineAutoTargetSuspended || _externalAutoTargetSuspended
            || blockRankerSwitch
            || (lockedTargetReplacementRule is null && eligibleRequest && current == _timelineRequestedTargetId))
        {
            return useVirtualTarget && _ownership.TryReturnVirtualTarget(in evalFrame, _exclusions, _ranker, out selectedObjectId);
        }

        if (state.DeferNormalSwitch)
        {
            _nextEvaluationAtMs = ctx.Now;
            return useVirtualTarget && _ownership.TryReturnVirtualTarget(in evalFrame, _exclusions, _ranker, out selectedObjectId);
        }

        var trackedTarget = useVirtualTarget ? _ownership.VirtualAttackTarget : _ownership.AutomaticTarget;
        if (ranked is not { } candidate)
        {
            if (ctx.Settings.KeepCurrentTarget || trackedTarget is not { } automatic || automatic.ObjectId != current)
                return useVirtualTarget && _ownership.TryReturnVirtualTarget(in evalFrame, _exclusions, _ranker, out selectedObjectId);

            var excluded = automaticTargetDisengaged || _exclusions.ExcludedTargets.Contains(automatic.ObjectId)
                || _ranker.GetExclusiveTarget(evalFrame) is { } required && required != automatic.ObjectId
                || context.Scene == SmartTargetScene.Field && evalFrame.EnemyList.IsAvailable && !evalFrame.EnemyList.Contains(automatic.ObjectId)
                    && (!TargetSelection.TryFindEntity(evalFrame, automatic.ObjectId, out var fieldTarget)
                        || !SmartTargetContext.CanSelectUnlistedFieldTarget(evalFrame, fieldTarget))
                || (context.Scene is SmartTargetScene.Fate or SmartTargetScene.Hunt
                    && TargetSelection.TryFindEntity(evalFrame, automatic.ObjectId, out var entity)
                    && !SmartTargetContext.IsFieldTreasureHuntEnemy(evalFrame, entity)
                    && !context.Allows(evalFrame, entity));
            if (!excluded)
                return useVirtualTarget && _ownership.TryReturnVirtualTarget(in evalFrame, _exclusions, _ranker, out selectedObjectId);

            if (useVirtualTarget)
            {
                _ownership.ClearVirtualTarget();
                if (CombatLog.IsActive)
                {
                    CombatLog.Info(
                        CombatLogCategory.Target,
                        "target.switch",
                        nameof(TargetSelectorService),
                        null,
                        CombatLog.Field("kind", "virtual_clear"),
                        CombatLog.Field("previousId", automatic.ObjectId),
                        CombatLog.Field("selectedId", 0UL));
                }
                return false;
            }

            if (!targets.TryClearTarget(automatic.ObjectId, automatic.DataId))
                return false;

            _ownership.RecordProgrammaticSwitch(current, nextTarget: null, ctx.Now);
            _ownership.ClearAutomaticTarget();
            if (CombatLog.IsActive)
            {
                CombatLog.Info(
                    CombatLogCategory.Target,
                    "target.switch",
                    nameof(TargetSelectorService),
                    null,
                    CombatLog.Field("kind", "clear"),
                    CombatLog.Field("previousId", automatic.ObjectId),
                    CombatLog.Field("selectedId", 0UL));
            }
            return true;
        }

        if (_timelineSwitchPolicy == TimelineTargetSwitchPolicy.LazyTurret
            && current is > 0 and var lazyCurrentId
            && candidate.ObjectId != lazyCurrentId
            && !state.UrgentSwitch)
        {
            var isExclusiveSwitch = _ranker.GetExclusiveTarget(evalFrame) is { } exclusiveId
                && exclusiveId == candidate.ObjectId;
            if (!isExclusiveSwitch && IsCurrentTargetAliveAndEligible(in evalFrame, lazyCurrentId, effectiveMaxRange))
                return useVirtualTarget && _ownership.TryReturnVirtualTarget(in evalFrame, _exclusions, _ranker, out selectedObjectId);
        }

        if (useVirtualTarget)
        {
            _lastSwitchTriggeredByDutyRule = triggeredDutyRule is not null;
            _lastSwitchDutyRuleNameKey = triggeredDutyRule?.Info?.NameKey;
            return TryCommitVirtualTarget(in candidate, current, ctx.Now, "virtual_select", out selectedObjectId);
        }

        var selected = candidate is { Category: CombatEntityCategory.Hostile, IsHostile: true }
            ? targets.TrySetHostileTarget(candidate.ObjectId, candidate.DataId, current)
            : targets.TrySetMechanicTarget(candidate.ObjectId, candidate.DataId, current);
        if (!selected)
            return false;

        selectedObjectId = candidate.ObjectId;
        _ownership.CommitAutomaticTarget(candidate.ObjectId, candidate.DataId, current, ctx.Now);
        _lastSwitchTriggeredByDutyRule = triggeredDutyRule is not null;
        _lastSwitchDutyRuleNameKey = triggeredDutyRule?.Info?.NameKey;
        if (CombatLog.IsActive)
        {
            CombatLog.Info(
                CombatLogCategory.Target,
                "target.switch",
                nameof(TargetSelectorService),
                null,
                CombatLog.Field("kind", "select"),
                CombatLog.Field("previousId", current ?? 0UL),
                CombatLog.Field("selectedId", candidate.ObjectId),
                CombatLog.Field("dataId", candidate.DataId),
                CombatLog.Field("aoeValid", aoeDecision.IsValid));
        }
        return true;
    }

    private void ResetAllState()
    {
        _ownership.ResetAll();
        _exclusions.ClearAll();
        _timelineRequestedTargetId = 0;
        _timelineRequestedTargetExpiresAtMs = 0;
        _lastExclusiveTargetState = default;
        _lastPriorityTargetsFingerprint = 0UL;
        _aoeDecision = default;
        _aoeHostileCount = 0;
        _lastScene = null;
    }

    private void ResetEvaluationCache(long now)
    {
        _nextEvaluationAtMs = now;
        _aoeDecision = default;
        _aoeHostileCount = 0;
    }

    private void PublishPriorityHint(ulong? current, in PriorityTargetSpec spec, in EntitySnapshot target)
    {
        if (spec.Priority > 0 && (spec.Priority >= 100 || (!_timelineAutoTargetSuspended && !_externalAutoTargetSuspended)))
            PendingForcedTargetId = current == target.ObjectId ? 0 : target.ObjectId;
    }

    private void PublishExclusiveHint(in CombatFrame frame, ulong? current, ulong forcedId)
    {
        if (forcedId != current && TargetSelection.TryFindEntity(in frame, forcedId, out var forced)
            && IsEligibleTarget(in frame, in forced) && !_exclusions.ParriedTargets.Contains(forcedId)
            && IsWithinRange(in frame, in forced, SelectionRangeYalms))
            PendingForcedTargetId = forcedId;
    }

    private bool TryCommitVirtualTarget(
        in EntitySnapshot entity,
        ulong? previousVirtualId,
        long now,
        string logKind,
        out ulong selectedObjectId)
    {
        _ownership.CommitVirtualTarget(entity.ObjectId, entity.DataId, now);
        selectedObjectId = entity.ObjectId;
        if (previousVirtualId != entity.ObjectId && CombatLog.IsActive)
        {
            CombatLog.Info(
                CombatLogCategory.Target,
                "target.switch",
                nameof(TargetSelectorService),
                null,
                CombatLog.Field("kind", logKind),
                CombatLog.Field("previousId", previousVirtualId ?? 0UL),
                CombatLog.Field("selectedId", entity.ObjectId),
                CombatLog.Field("dataId", entity.DataId));
        }
        return true;
    }

    private bool TryCommitTimelineRequestedTarget(in EntitySnapshot entity, ulong? current, long now, out ulong selectedObjectId)
    {
        selectedObjectId = 0;
        var selected = entity is { Category: CombatEntityCategory.Hostile, IsHostile: true }
            ? targets.TrySetHostileTarget(entity.ObjectId, entity.DataId, current)
            : targets.TrySetMechanicTarget(entity.ObjectId, entity.DataId, current);
        if (!selected)
            return false;

        selectedObjectId = entity.ObjectId;
        _ownership.CommitAutomaticTarget(entity.ObjectId, entity.DataId, current, now);
        if (CombatLog.IsActive)
        {
            CombatLog.Info(
                CombatLogCategory.Target,
                "target.switch",
                nameof(TargetSelectorService),
                null,
                CombatLog.Field("kind", "timeline_request"),
                CombatLog.Field("previousId", current ?? 0UL),
                CombatLog.Field("selectedId", entity.ObjectId),
                CombatLog.Field("dataId", entity.DataId));
        }
        return true;
    }

    private bool TryCommitPriorityTarget(in EntitySnapshot entity, ulong? current, long now, int priority, out ulong selectedObjectId)
    {
        selectedObjectId = 0;
        if (!targets.TrySetHostileTarget(entity.ObjectId, entity.DataId, current))
            return false;

        selectedObjectId = entity.ObjectId;
        _ownership.CommitAutomaticTarget(entity.ObjectId, entity.DataId, current, now);
        if (CombatLog.IsActive)
        {
            CombatLog.Info(
                CombatLogCategory.Target,
                "target.switch",
                nameof(TargetSelectorService),
                null,
                CombatLog.Field("kind", "mechanics_priority"),
                CombatLog.Field("previousId", current ?? 0UL),
                CombatLog.Field("selectedId", entity.ObjectId),
                CombatLog.Field("dataId", entity.DataId),
                CombatLog.Field("priority", priority));
        }
        return true;
    }

    private bool TryResolveBestPriorityTarget(
        in CombatFrame frame,
        ReadOnlySpan<PriorityTargetSpec> specs,
        ReadOnlySpan<CombatHintSpec> directionalParries,
        out PriorityTargetSpec matchedSpec,
        out EntitySnapshot entity)
    {
        var currentId = frame.CurrentTarget.ObjectId ?? 0UL;
        var hasBest = false;
        var bestPriority = int.MinValue;
        var bestIsCurrent = false;
        var bestDistance = float.PositiveInfinity;
        PriorityTargetSpec bestSpec = default;
        EntitySnapshot bestEntity = default;

        var hasParriedFallback = false;
        var bestParriedPriority = int.MinValue;
        var bestParriedIsCurrent = false;
        var bestParriedDistance = float.PositiveInfinity;
        PriorityTargetSpec parriedFallbackSpec = default;
        EntitySnapshot parriedFallbackEntity = default;

        for (var i = 0; i < specs.Length; i++)
        {
            ref readonly var spec = ref specs[i];
            if (spec.Kind == PriorityTargetKind.Forbidden)
                continue;
            if (hasBest && spec.Priority < bestPriority)
                continue;

            if (!TryResolvePriorityTarget(in frame, in spec, directionalParries, skipParried: true, out var resolved, out var parriedCandidate, out var hasParried))
            {
                if (!hasBest && hasParried)
                {
                    var parriedIsCurrent = currentId != 0UL && parriedCandidate.ObjectId == currentId;
                    var parriedDist = FrameQuery.HitboxDistanceYalms(frame.Player, parriedCandidate) is { } pd && float.IsFinite(pd)
                        ? pd
                        : float.PositiveInfinity;
                    if (!hasParriedFallback || spec.Priority > bestParriedPriority)
                    {
                        hasParriedFallback = true;
                        bestParriedPriority = spec.Priority;
                        bestParriedIsCurrent = parriedIsCurrent;
                        bestParriedDistance = parriedDist;
                        parriedFallbackSpec = spec;
                        parriedFallbackEntity = parriedCandidate;
                    }
                    else if (spec.Priority == bestParriedPriority)
                    {
                        if (parriedIsCurrent)
                        {
                            bestParriedIsCurrent = true;
                            bestParriedDistance = parriedDist;
                            parriedFallbackSpec = spec;
                            parriedFallbackEntity = parriedCandidate;
                        }
                        else if (!bestParriedIsCurrent && parriedDist < bestParriedDistance)
                        {
                            bestParriedDistance = parriedDist;
                            parriedFallbackSpec = spec;
                            parriedFallbackEntity = parriedCandidate;
                        }
                    }
                }
                continue;
            }

            var isCurrent = currentId != 0UL && resolved.ObjectId == currentId;
            var dist = FrameQuery.HitboxDistanceYalms(frame.Player, resolved) is { } d && float.IsFinite(d)
                ? d
                : float.PositiveInfinity;

            if (!hasBest || spec.Priority > bestPriority)
            {
                hasBest = true;
                bestPriority = spec.Priority;
                bestIsCurrent = isCurrent;
                bestDistance = dist;
                bestSpec = spec;
                bestEntity = resolved;
            }
            else if (spec.Priority == bestPriority)
            {
                if (isCurrent)
                {
                    bestIsCurrent = true;
                    bestDistance = dist;
                    bestSpec = spec;
                    bestEntity = resolved;
                }
                else if (!bestIsCurrent && dist < bestDistance)
                {
                    bestDistance = dist;
                    bestSpec = spec;
                    bestEntity = resolved;
                }
            }
        }

        if (hasBest)
        {
            matchedSpec = bestSpec;
            entity = bestEntity;
            return true;
        }

        if (hasParriedFallback)
        {
            matchedSpec = parriedFallbackSpec;
            entity = parriedFallbackEntity;
            return true;
        }

        matchedSpec = default;
        entity = default;
        return false;
    }

    private bool TryResolvePriorityTarget(
        in CombatFrame frame,
        in PriorityTargetSpec spec,
        ReadOnlySpan<CombatHintSpec> directionalParries,
        bool skipParried,
        out EntitySnapshot entity,
        out EntitySnapshot parriedFallback,
        out bool hasParriedFallback)
    {
        parriedFallback = default;
        hasParriedFallback = false;

        if (spec.EntityId != 0)
        {
            if (spec.EntityId != frame.Player.ObjectId
                && TargetSelection.TryFindEntity(frame, spec.EntityId, out entity)
                && IsEligiblePriorityEnemy(in frame, in entity)
                && IsWithinRange(in frame, in entity, SelectionRangeYalms))
            {
                if (skipParried && TargetExclusionState.IsBlockedByDirectionalParry(in frame, in entity, directionalParries))
                {
                    parriedFallback = entity;
                    hasParriedFallback = true;
                    entity = default;
                    return false;
                }
                return true;
            }
            entity = default;
            return false;
        }

        if (spec.DataId == 0)
        {
            entity = default;
            return false;
        }

        var entities = frame.Entities.Span;
        var bestIndex = -1;
        var bestDistance = float.PositiveInfinity;
        var bestParriedIndex = -1;
        var bestParriedDistance = float.PositiveInfinity;
        for (var i = 0; i < entities.Length; i++)
        {
            ref readonly var candidate = ref entities[i];
            if (candidate.DataId != spec.DataId
                || candidate.ObjectId == frame.Player.ObjectId
                || !IsEligiblePriorityEnemy(in frame, in candidate))
            {
                continue;
            }

            if (FrameQuery.HitboxDistanceYalms(frame.Player, candidate) is not { } distance
                || !float.IsFinite(distance) || distance > SelectionRangeYalms)
                continue;

            if (skipParried && TargetExclusionState.IsBlockedByDirectionalParry(in frame, in candidate, directionalParries))
            {
                if (bestParriedIndex < 0 || distance < bestParriedDistance)
                {
                    bestParriedIndex = i;
                    bestParriedDistance = distance;
                }
                continue;
            }

            if (bestIndex < 0 || distance < bestDistance)
            {
                bestIndex = i;
                bestDistance = distance;
            }
        }

        if (bestIndex >= 0)
        {
            entity = entities[bestIndex];
            return true;
        }

        if (bestParriedIndex >= 0)
        {
            parriedFallback = entities[bestParriedIndex];
            hasParriedFallback = true;
        }

        entity = default;
        return false;
    }

    private bool IsEligiblePriorityEnemy(in CombatFrame frame, in EntitySnapshot entity)
        => entity is { Category: CombatEntityCategory.Hostile, IsHostile: true } && IsEligibleTarget(in frame, in entity);

    private bool IsEligibleTarget(in CombatFrame frame, in EntitySnapshot entity)
    {
        if (entity.ObjectId == 0 || entity.ObjectId == frame.Player.ObjectId)
            return false;
        if (entity.IsDead != false || entity.CurrentHp == 0 || entity.CurrentHp == 1 || entity.IsTargetable != true)
            return false;
        return !_exclusions.ExcludedTargets.Contains(entity.ObjectId)
            && !_exclusions.BlockedTargets.Contains(entity.ObjectId)
            && _ranker.IsAllowedByDuty(frame, entity.ObjectId);
    }

    private (bool IsCombatEntity, bool IsInvalidOrUndamageable, bool IsParryBlocked) InspectCurrentTarget(
        in CombatFrame frame,
        ulong? current,
        ReadOnlySpan<CombatHintSpec> directionalParries)
    {
        if (current is not > 0)
            return (false, false, false);

        var currentId = current.Value;
        if (!TargetSelection.TryFindEntity(frame, currentId, out var currentEntity))
        {
            if (IsPartyMember(in frame, currentId))
                return (false, false, false);
            return (true, true, false);
        }

        var isCombatEntity = currentEntity.Category == CombatEntityCategory.Hostile
            || currentEntity.IsHostile == true
            || _ownership.AutomaticTarget?.ObjectId == currentId
            || _ranker.IsMechanicTargetEntity(frame, currentEntity);
        if (!isCombatEntity)
            return (false, false, false);

        var invalid = currentEntity.IsDead != false
            || currentEntity.CurrentHp == 0
            || currentEntity.CurrentHp == 1
            || currentEntity.IsTargetable != true
            || _exclusions.ExcludedTargets.Contains(currentId)
            || _exclusions.BlockedTargets.Contains(currentId)
            || !_ranker.IsAllowedByDuty(frame, currentId);
        if (invalid)
            return (true, true, false);

        var parryBlocked = TargetExclusionState.IsBlockedByDirectionalParry(in frame, in currentEntity, directionalParries);
        return (true, false, parryBlocked);
    }

    private bool IsCurrentTargetAliveAndEligible(in CombatFrame frame, ulong currentId, float maxRangeYalms)
    {
        if (_exclusions.ExcludedTargets.Contains(currentId) || _exclusions.BlockedTargets.Contains(currentId))
            return false;
        if (!TargetSelection.TryFindEntity(frame, currentId, out var entity))
            return false;
        if (entity.IsDead != false || entity.CurrentHp == 0 || entity.CurrentHp == 1 || entity.IsTargetable != true)
            return false;
        return IsWithinRange(in frame, in entity, maxRangeYalms);
    }

    private bool CanKeepDeepDungeonTarget(in CombatFrame frame, ulong objectId, bool allowUnengaged)
    {
        if (!TargetSelection.TryFindEntity(frame, objectId, out var entity))
            return false;
        if (entity.InCombat == true)
            return true;
        return allowUnengaged && !_exclusions.BlockedTargets.Contains(objectId) && !_exclusions.ExcludedTargets.Contains(objectId)
            && EnemyTargetRanker.UnengagedDistance(frame, entity).HasValue
            && _ranker.IsAllowedByDuty(frame, objectId);
    }

    private static bool IsWithinRange(in CombatFrame frame, in EntitySnapshot entity, float maxRangeYalms)
    {
        if (maxRangeYalms <= 0f)
            return true;
        return FrameQuery.HitboxDistanceYalms(frame.Player, entity) is { } distance
            && float.IsFinite(distance) && distance <= maxRangeYalms;
    }

    private static TargetSelectorPriority? MapTimelinePriority(TimelineTargetPriority priority) => priority switch
    {
        TimelineTargetPriority.Nearest => TargetSelectorPriority.Nearest,
        TimelineTargetPriority.HighestMaxHp => TargetSelectorPriority.HighestMaxHp,
        TimelineTargetPriority.LowestMaxHp => TargetSelectorPriority.LowestMaxHp,
        TimelineTargetPriority.HighestCurrentHp => TargetSelectorPriority.HighestCurrentHp,
        TimelineTargetPriority.LowestCurrentHp => TargetSelectorPriority.LowestCurrentHp,
        _ => null,
    };

    private static bool IsEngaged(in CombatFrame frame, ulong objectId) =>
        TargetSelection.TryFindEntity(frame, objectId, out var entity) && entity.InCombat == true;

    private static bool IsPartyMember(in CombatFrame frame, ulong objectId)
    {
        foreach (ref readonly var member in frame.Party.Span)
        {
            if (member.ObjectId == objectId)
                return true;
        }
        return false;
    }

    private static bool IsCachedAoeActionReady(in CombatFrame frame, ActionCatalogKey actionKey)
    {
        if (string.IsNullOrEmpty(actionKey.Value) || FrameQuery.Action(frame, actionKey) is not { } state)
            return true;
        if (state.Availability != Availability.Available || state.IsUnlocked != true || state.IsResourceSufficient == false)
            return false;
        var gcdRemainingMs = Math.Max(0L, frame.ExecutionWindow.GcdRemainingMs ?? 0L);
        return state.CooldownRemainingMs is not > 0 || state.CooldownRemainingMs <= gcdRemainingMs + 50L;
    }

    private static int CountLiveHostileEntities(ReadOnlySpan<EntitySnapshot> entities)
    {
        var count = 0;
        for (var i = 0; i < entities.Length; i++)
        {
            ref readonly var entity = ref entities[i];
            if (entity is { ObjectId: > 0, Category: CombatEntityCategory.Hostile, IsHostile: true, IsDead: false, CurrentHp: not 0, IsTargetable: true })
                count++;
        }
        return count;
    }

    private readonly ref struct SelectorFrameContext(
        TargetSelectorSettings settings,
        IMechanicPriorityTargetSource? activePrioritySource,
        ReadOnlySpan<CombatHintSpec> directionalParries,
        IReadOnlyList<TimelineTarget>? timelineTargets,
        bool inDeepDungeon,
        bool waitingForDuty,
        bool scriptedTargetsOnly,
        bool canScoreAoe,
        bool inCombat,
        ushort? activeFateId,
        long now)
    {
        public TargetSelectorSettings Settings { get; } = settings;
        public IMechanicPriorityTargetSource? ActivePrioritySource { get; } = activePrioritySource;
        public ReadOnlySpan<CombatHintSpec> DirectionalParries { get; } = directionalParries;
        public IReadOnlyList<TimelineTarget>? TimelineTargets { get; } = timelineTargets;
        public bool InDeepDungeon { get; } = inDeepDungeon;
        public bool WaitingForDuty { get; } = waitingForDuty;
        public bool ScriptedTargetsOnly { get; } = scriptedTargetsOnly;
        public bool CanScoreAoe { get; } = canScoreAoe;
        public bool InCombat { get; } = inCombat;
        public ushort? ActiveFateId { get; } = activeFateId;
        public long Now { get; } = now;
    }

    private readonly record struct CurrentTargetEvaluation(
        ulong CurrentId,
        bool GazeActive,
        bool InvalidOrUndamageable,
        bool ParryBlocked,
        bool UrgentSwitch,
        bool AliveAndEligible,
        bool DeferSwitchForCast,
        bool GazeDefer,
        bool DeferNormalSwitch);
}
