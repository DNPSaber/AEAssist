using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Log;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Modules;
using AEAssist4.Framework.OnlineData;
using AEAssist4.Mechanics;

namespace AEAssist4.TargetSelector;

// 按战斗帧评估 AoE 建议，按用户设置自动切换或清除硬目标。
[Service(typeof(ICombatFrameTargetSelector))]
internal sealed class TargetSelectorService(
    Configuration configuration,
    IMemApiTarget targets,
    IEnumerable<IDutyTargetRule> dutyRules,
    OnlineDataCenter? onlineData = null,
    CombatTimelineService? timeline = null,
    StatusDamageGate? statusDamageGate = null,
    MechanicsWorldHintsChannel? mechanicsHints = null) : ICombatFrameTargetSelector
{
    private const long EvaluationIntervalMs = 150;
    private const long ManualSelectionHoldMs = 1_200;
    private const long ProgrammaticSwitchGraceMs = 100;
    private const float RequestedTargetMaxRangeYalms = 30f;
    private const float SelectionRangeYalms = 30f;

    private readonly EnemyTargetRanker _ranker = new(dutyRules, targets.CanAttackUnflaggedBattleNpc);
    private readonly Func<IReadOnlySet<uint>?>? _invincibleStatus = onlineData is null ? null : () => onlineData.InvincibleStatus;
    private readonly StatusDamageGate? _statusDamageGate = statusDamageGate;
    // 带专属副本规则的地图由专属规则处理（其中可能有「破狱」这类例外），通用状态限制不介入。
    private readonly HashSet<uint> _dutyRuleTerritories = dutyRules.SelectMany(static rule => rule.TerritoryIds).ToHashSet();
    private HashSet<ulong> _excludedTargets = [];
    private HashSet<ulong> _nextExcludedTargets = [];
    private HashSet<ulong> _blockedTargets = new(16);
    private HashSet<ulong> _nextBlockedTargets = new(16);
    private (uint TerritoryId, ulong RuntimeSessionId, ulong PlayerId)? _scope;
    private ulong? _observedTarget;
    private ulong? _programmaticPreviousTarget;
    private long _programmaticSwitchUntilMs;
    private (ulong ObjectId, uint DataId)? _automaticTarget;
    private (bool AutoSelectEnabled, bool PrioritizeAttackMarkers, TargetSelectorPriority Priority,
        ushort? ActiveFateId, bool InDeepDungeon, bool AllowUnengagedInDeepDungeon, bool WaitingForDuty,
        bool TimelineSuspended, bool ExternalSuspended, TimelineTargetPriority TimelinePriority,
        TimelineTargetSwitchPolicy TimelineSwitchPolicy, float TimelineSwitchMaxRangeYalms) _strategy;
    private long _nextEvaluationAtMs;
    private long _preserveCurrentUntilMs;
    // AoE提供者是否在场。它在启用/暂停/停止/计划切换时会变，而"没有提供者"的那一帧
    // 仍然是一次评估——会把 `_nextEvaluationAtMs` 往后推 150ms。提供者刚上线的那一帧
    // 若被这段间隔压掉，首发 GCD 就用旧目标出手（机工 2870/2866 用例）。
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

    public bool LastSwitchTriggeredByDutyRule => _lastSwitchTriggeredByDutyRule;
    public string? LastSwitchDutyRuleNameKey => _lastSwitchDutyRuleNameKey;
    public bool IsExternalAutoTargetSuspended => _externalAutoTargetSuspended;

    internal TargetSelectorService(Configuration configuration, IMemApiTarget targets, IEnumerable<IDutyTargetRule> dutyRules,
        Func<IReadOnlySet<uint>?> invincibleStatus) : this(configuration, targets, dutyRules)
        => _invincibleStatus = invincibleStatus;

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

    public bool TrySelectTarget(in CombatFrame frame, out ulong selectedObjectId) =>
        TrySelectTarget(frame, null, 0, out selectedObjectId, out _);

    public bool TrySelectTarget(in CombatFrame frame, IAoeTargetingProvider? aoe, long epoch, out ulong selectedObjectId,
        out AoeTargetingDecision aoeDecision)
    {
        selectedObjectId = 0;
        aoeDecision = default;
        _lastSwitchTriggeredByDutyRule = false;
        _lastSwitchDutyRuleNameKey = null;
        var inDeepDungeon = frame.Encounter.InDeepDungeon == true;
        // 通用副本等待起始圈解开。深层迷宫检查敌人自身的进战状态。
        var waitingForDuty = frame.Encounter.IsDutyStarted == false && !inDeepDungeon;
        var canScoreAoe = !waitingForDuty && aoe is not null && EnemyTargetRanker.CanScoreAoe(frame);
        if (configuration.TargetSelector is not { } settings
            || (!settings.Enabled && !canScoreAoe)
            || frame.Header.TerritoryId == 0
            || frame.Encounter.IsPvp != false
            || TargetSelection.PhaseOf(frame) == TargetSelectionPhase.Countdown)
        {
            _scope = null;
            _blockedTargets.Clear();
            _aoeDecision = default;
            _aoeHostileCount = 0;
            return false;
        }

        var scope = (frame.Header.TerritoryId, frame.Header.RuntimeSessionId, frame.Player.ObjectId);
        var now = frame.Header.SampledAtMs;
        var current = frame.CurrentTarget.ObjectId;
        if (_scope != scope)
        {
            _scope = scope;
            _excludedTargets.Clear();
            _blockedTargets.Clear();
            _timelineRequestedTargetId = 0;
            _timelineRequestedTargetExpiresAtMs = 0;
            _observedTarget = current;
            _programmaticPreviousTarget = null;
            _programmaticSwitchUntilMs = 0;
            _automaticTarget = null;
            _nextEvaluationAtMs = now;
            _preserveCurrentUntilMs = now;
            _aoeDecision = default;
            _aoeHostileCount = 0;
        }
        else if (current != _observedTarget)
        {
            // 客户端目标状态回写可能滞后 1–2 帧：在短暂同步宽限窗内仍观测到切换前的旧目标时，
            // 不误判为玩家手动切目标，避免清空自动状态并绕过 150ms 节流造成 8ms 内重复切目标。
            if (IsWithinProgrammaticSwitchGrace(in frame, current, now))
            {
                // 等待客户端回写确认；保留 _observedTarget、_automaticTarget 与节流截止时刻。
            }
            else
            {
                _observedTarget = current;
                _programmaticPreviousTarget = null;
                _programmaticSwitchUntilMs = 0;
                _automaticTarget = null;
                _preserveCurrentUntilMs = current is > 0 ? now + ManualSelectionHoldMs : now;
                _nextEvaluationAtMs = now;
                _aoeDecision = default;
                _aoeHostileCount = 0;
            }
        }
        else if (_programmaticSwitchUntilMs != 0)
        {
            _programmaticPreviousTarget = null;
            _programmaticSwitchUntilMs = 0;
        }

        if (waitingForDuty && !SmartTargetContext.IsFieldTreasureHuntArea(frame))
        {
            _nextEvaluationAtMs = now;
            _aoeDecision = default;
            _aoeHostileCount = 0;
            return false;
        }

        if (!settings.Enabled)
            _automaticTarget = null;

        var provider = (canScoreAoe, canScoreAoe ? epoch : 0);
        var allowUnengaged = inDeepDungeon && settings.AllowUnengagedInDeepDungeon;
        var strategy = (settings.Enabled, settings.PrioritizeAttackMarkers, settings.Priority,
            frame.Encounter.ActiveFateId, inDeepDungeon, allowUnengaged, waitingForDuty,
            _timelineAutoTargetSuspended, _externalAutoTargetSuspended, _timelinePriorityOverride,
            _timelineSwitchPolicy, _timelineSwitchMaxRangeYalms);
        if (provider != _aoeProvider || strategy != _strategy)
        {
            _aoeProvider = provider;
            _strategy = strategy;
            _nextEvaluationAtMs = now;
            _aoeDecision = default;
            _aoeHostileCount = 0;
        }

        var hasActiveRequestedTarget = _timelineRequestedTargetId != 0 && now < _timelineRequestedTargetExpiresAtMs;
        if (_timelineRequestedTargetId != 0 && !hasActiveRequestedTarget)
        {
            _timelineRequestedTargetId = 0;
            _timelineRequestedTargetExpiresAtMs = 0;
        }

        var keepCurrentHardTarget = settings.KeepCurrentTarget && current is > 0;
        if (keepCurrentHardTarget && !canScoreAoe && !hasActiveRequestedTarget)
            return false;

        // 脱战且视野内没有任何敌对实体时，跳过全量 512 状态与 256 实体的排除扫描。
        var inCombat = (frame.Encounter.InCombat ?? frame.Player.InCombat) == true;
        var exclusionsChanged = false;
        if (inCombat || HasHostileEntity(frame.Entities.Span))
        {
            // 排除目标变化后立即重评硬目标和上一发 AoE 的覆盖范围。
            exclusionsChanged = RefreshExcludedTargets(frame, settings);
        }
        else if (_excludedTargets.Count > 0)
        {
            _excludedTargets.Clear();
            exclusionsChanged = true;
        }
        var blockedChanged = RefreshBlockedTargets(frame, now);

        var switchPolicy = _timelineSwitchPolicy;
        var gazeActive = frame.WorldHints.ForbiddenDirectionsActive;
        var prioritySpecOpt = settings.Enabled ? mechanicsHints?.LatestPriorityTarget : null;
        var needCurrentValidity = prioritySpecOpt.HasValue
            || switchPolicy is TimelineTargetSwitchPolicy.WaitCastEnd or TimelineTargetSwitchPolicy.LazyTurret
                && (frame.Player.IsCasting == true || gazeActive);
        var currentId = current ?? 0UL;
        var currentAliveAndEligible = needCurrentValidity && current is > 0 && IsCurrentTargetAliveAndEligible(in frame, currentId, 0f);
        var deferSwitchForCast = switchPolicy is TimelineTargetSwitchPolicy.WaitCastEnd or TimelineTargetSwitchPolicy.LazyTurret
            && frame.Player.IsCasting == true
            && currentAliveAndEligible;
        var gazeDefer = switchPolicy is TimelineTargetSwitchPolicy.WaitCastEnd or TimelineTargetSwitchPolicy.LazyTurret
            && gazeActive
            && currentAliveAndEligible;
        var deferNormalSwitch = deferSwitchForCast || gazeDefer;
        var effectiveMaxRange = _timelineSwitchMaxRangeYalms > 0f
            ? MathF.Min(SelectionRangeYalms, _timelineSwitchMaxRangeYalms)
            : SelectionRangeYalms;

        // 机制求解器优先目标分级抢占（>=1000 灭团级立即转火；100..999 等读条结束且覆盖炮台保持；<100 严格遵守软策略）。
        var blockRankerSwitch = false;
        if (prioritySpecOpt is { } prioritySpec
            && TryResolvePriorityTarget(in frame, in prioritySpec, out var priorityEntity))
        {
            var priority = prioritySpec.Priority;
            var onPriorityTarget = current == priorityEntity.ObjectId;
            if (priority >= 1000)
            {
                if (onPriorityTarget)
                {
                    blockRankerSwitch = true;
                    if (!canScoreAoe)
                        return false;
                }
                else if (gazeActive && currentAliveAndEligible
                    && (frame.WorldHints.MaxCastTimeMs != 0 || !frame.HoldCasts))
                {
                    _nextEvaluationAtMs = now;
                    blockRankerSwitch = true;
                    if (!canScoreAoe)
                        return false;
                }
                else if (keepCurrentHardTarget)
                {
                    blockRankerSwitch = true;
                    if (!canScoreAoe)
                        return false;
                }
                else if (TryCommitPriorityTarget(in priorityEntity, current, now, priority, out selectedObjectId))
                {
                    return true;
                }
                else
                {
                    blockRankerSwitch = true;
                }
            }
            else if (priority >= 100)
            {
                if (onPriorityTarget)
                {
                    blockRankerSwitch = true;
                    if (!canScoreAoe)
                        return false;
                }
                else if (frame.Player.IsCasting == true && currentAliveAndEligible)
                {
                    _nextEvaluationAtMs = now;
                    blockRankerSwitch = true;
                    if (!canScoreAoe)
                        return false;
                }
                else if (gazeDefer)
                {
                    _nextEvaluationAtMs = now;
                    blockRankerSwitch = true;
                    if (!canScoreAoe)
                        return false;
                }
                else if (keepCurrentHardTarget)
                {
                    blockRankerSwitch = true;
                    if (!canScoreAoe)
                        return false;
                }
                else if (now >= _preserveCurrentUntilMs)
                {
                    if (TryCommitPriorityTarget(in priorityEntity, current, now, priority, out selectedObjectId))
                        return true;
                    blockRankerSwitch = true;
                }
            }
            else if (!_timelineAutoTargetSuspended && !_externalAutoTargetSuspended)
            {
                if (onPriorityTarget)
                {
                    blockRankerSwitch = true;
                    if (!canScoreAoe)
                        return false;
                }
                else if (deferNormalSwitch)
                {
                    _nextEvaluationAtMs = now;
                    blockRankerSwitch = true;
                    if (!canScoreAoe)
                        return false;
                }
                else if (keepCurrentHardTarget)
                {
                    blockRankerSwitch = true;
                    if (!canScoreAoe)
                        return false;
                }
                else if (now >= _preserveCurrentUntilMs
                    && IsWithinRange(in frame, in priorityEntity, effectiveMaxRange)
                    && !(switchPolicy == TimelineTargetSwitchPolicy.LazyTurret
                        && currentAliveAndEligible
                        && IsCurrentTargetAliveAndEligible(in frame, currentId, effectiveMaxRange)))
                {
                    if (TryCommitPriorityTarget(in priorityEntity, current, now, priority, out selectedObjectId))
                        return true;
                }
            }
        }

        // 时间轴显式目标仲裁槽：尊重无敌/不可选/视线阻挡/手动宽限期，独立于自动选敌暂缓生效。
        if (!blockRankerSwitch && hasActiveRequestedTarget && settings.Enabled && now >= _preserveCurrentUntilMs)
        {
            if (current == _timelineRequestedTargetId)
            {
                if (!canScoreAoe)
                    return false;
            }
            else if (deferNormalSwitch)
            {
                _nextEvaluationAtMs = now;
                if (!canScoreAoe)
                    return false;
            }
            else if (keepCurrentHardTarget)
            {
                if (!canScoreAoe)
                    return false;
            }
            else if (TryApplyTimelineRequestedTarget(in frame, current, now, out selectedObjectId))
            {
                return true;
            }
        }

        var currentBlocked = !settings.KeepCurrentTarget && current is > 0 && _blockedTargets.Contains(currentId);
        var aoeTargetBlocked = _aoeDecision.IsValid && _blockedTargets.Contains(_aoeDecision.ObjectId);
        var automaticTargetDisengaged = inDeepDungeon && !settings.KeepCurrentTarget
            && _automaticTarget is { } tracked && tracked.ObjectId == current
            && !CanKeepDeepDungeonTarget(frame, tracked.ObjectId, allowUnengaged);
        var liveHostileCount = canScoreAoe ? CountLiveHostileEntities(frame.Entities.Span) : 0;
        var aoeDecisionStale = _aoeDecision.IsValid
            && (liveHostileCount < _aoeHostileCount
                || liveHostileCount <= 1
                || !IsCachedAoeActionReady(frame, _aoeDecision.ActionKey));
        // 副本状态、视线拒绝记忆、存活敌人数下降或原技能不再就绪可能在节流期内使当前目标或 AoE 决策失效。
        if (!exclusionsChanged && !blockedChanged && !currentBlocked && !aoeTargetBlocked && !automaticTargetDisengaged && !aoeDecisionStale && now < _nextEvaluationAtMs
            && (!_aoeDecision.IsValid
                || (!inDeepDungeon || IsEngaged(frame, _aoeDecision.ObjectId))
                    && _ranker.IsAllowedByDuty(frame, _aoeDecision.ObjectId)))
        {
            if (_aoeDecision.IsValid && TargetSelection.Admit(frame, _aoeDecision.ObjectId) == TargetAdmission.Admitted)
                aoeDecision = _aoeDecision;
            return false;
        }

        _nextEvaluationAtMs = now + EvaluationIntervalMs;
        _aoeDecision = default;
        _aoeHostileCount = 0;
        var context = SmartTargetContext.Resolve(frame);
        var timelineTargets = (_explicitTimelineSchedule ?? timeline?.Current)?.Targets;
        var priorityOverride = MapTimelinePriority(_timelinePriorityOverride);
        var ranked = _ranker.Pick(frame, settings, preserveCurrent: now < _preserveCurrentUntilMs,
            out aoeDecision, out var triggeredDutyRule, canScoreAoe ? aoe : null, epoch, _excludedTargets, context, treasureHuntOnly: waitingForDuty,
            automaticTargetId: _automaticTarget?.ObjectId,
            timelineTargets: timelineTargets,
            priorityOverride: priorityOverride,
            blockedTargets: _blockedTargets);
        _aoeDecision = aoeDecision;
        _aoeHostileCount = aoeDecision.IsValid ? liveHostileCount : 0;
        if (!settings.Enabled || _timelineAutoTargetSuspended || _externalAutoTargetSuspended)
            return false;
        if (blockRankerSwitch)
            return false;
        if (hasActiveRequestedTarget && current == _timelineRequestedTargetId)
            return false;

        if (deferNormalSwitch)
        {
            _nextEvaluationAtMs = now;
            return false;
        }

        if (ranked is not { } candidate)
        {
            // 没有替代目标时，只释放选择器自己留下的已被排除或超出活动范围的目标。
            if (settings.KeepCurrentTarget || _automaticTarget is not { } automatic || automatic.ObjectId != current)
                return false;

            var excluded = automaticTargetDisengaged || _excludedTargets.Contains(automatic.ObjectId)
                || _ranker.GetExclusiveTarget(frame) is { } required && required != automatic.ObjectId
                || context.Scene == SmartTargetScene.Field && frame.EnemyList.IsAvailable && !frame.EnemyList.Contains(automatic.ObjectId)
                    && (!TargetSelection.TryFindEntity(frame, automatic.ObjectId, out var fieldTarget)
                        || !SmartTargetContext.CanSelectUnlistedFieldTarget(frame, fieldTarget))
                || (context.Scene is SmartTargetScene.Fate or SmartTargetScene.Hunt
                    && TargetSelection.TryFindEntity(frame, automatic.ObjectId, out var entity)
                    && !SmartTargetContext.IsFieldTreasureHuntEnemy(frame, entity)
                    && !context.Allows(frame, entity));
            if (!excluded || !targets.TryClearTarget(automatic.ObjectId, automatic.DataId))
                return false;

            RecordProgrammaticTargetChange(current, nextTarget: null, now);
            _automaticTarget = null;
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
        if (switchPolicy == TimelineTargetSwitchPolicy.LazyTurret
            && current is > 0 and var lazyCurrentId
            && candidate.ObjectId != lazyCurrentId)
        {
            var isExclusiveSwitch = _ranker.GetExclusiveTarget(frame) is { } exclusiveId
                && exclusiveId == candidate.ObjectId;
            if (!isExclusiveSwitch && IsCurrentTargetAliveAndEligible(in frame, lazyCurrentId, effectiveMaxRange))
                return false;
        }

        // 副本规则或客户端的攻击判定允许部分战斗 NPC 绕过敌对标志。
        var selected = candidate is { Category: CombatEntityCategory.Hostile, IsHostile: true }
            ? targets.TrySetHostileTarget(candidate.ObjectId, candidate.DataId, current)
            : targets.TrySetMechanicTarget(candidate.ObjectId, candidate.DataId, current);
        if (!selected)
            return false;

        selectedObjectId = candidate.ObjectId;
        RecordProgrammaticTargetChange(current, candidate.ObjectId, now);
        _automaticTarget = (candidate.ObjectId, candidate.DataId);
        _preserveCurrentUntilMs = now;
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

    private bool TryApplyTimelineRequestedTarget(in CombatFrame frame, ulong? current, long now, out ulong selectedObjectId)
    {
        selectedObjectId = 0;
        var requestedId = _timelineRequestedTargetId;
        if (requestedId == 0 || requestedId == frame.Player.ObjectId)
            return false;
        if (!TargetSelection.TryFindEntity(frame, requestedId, out var entity))
            return false;
        if (entity.IsDead != false || entity.CurrentHp == 0 || entity.CurrentHp == 1 || entity.IsTargetable != true)
            return false;
        if (_excludedTargets.Contains(requestedId) || _blockedTargets.Contains(requestedId))
            return false;
        if (FrameQuery.HitboxDistanceYalms(frame.Player, entity) is not { } distance
            || !float.IsFinite(distance) || distance > RequestedTargetMaxRangeYalms)
            return false;

        var selected = entity is { Category: CombatEntityCategory.Hostile, IsHostile: true }
            ? targets.TrySetHostileTarget(entity.ObjectId, entity.DataId, current)
            : targets.TrySetMechanicTarget(entity.ObjectId, entity.DataId, current);
        if (!selected)
            return false;

        selectedObjectId = entity.ObjectId;
        RecordProgrammaticTargetChange(current, entity.ObjectId, now);
        _automaticTarget = (entity.ObjectId, entity.DataId);
        _preserveCurrentUntilMs = now;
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

    private bool TryResolvePriorityTarget(in CombatFrame frame, in PriorityTargetSpec spec, out EntitySnapshot entity)
    {
        if (spec.EntityId != 0)
        {
            if (spec.EntityId != frame.Player.ObjectId
                && TargetSelection.TryFindEntity(frame, spec.EntityId, out entity)
                && IsEligiblePriorityEnemy(in frame, in entity)
                && IsWithinRange(in frame, in entity, SelectionRangeYalms))
            {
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

        entity = default;
        return false;
    }

    private bool IsEligiblePriorityEnemy(in CombatFrame frame, in EntitySnapshot entity)
    {
        if (entity.ObjectId == 0 || entity.ObjectId == frame.Player.ObjectId)
            return false;
        if (entity.Category != CombatEntityCategory.Hostile || entity.IsHostile != true)
            return false;
        if (entity.IsDead != false || entity.CurrentHp == 0 || entity.CurrentHp == 1 || entity.IsTargetable != true)
            return false;
        return !_excludedTargets.Contains(entity.ObjectId) && !_blockedTargets.Contains(entity.ObjectId);
    }

    private static bool IsWithinRange(in CombatFrame frame, in EntitySnapshot entity, float maxRangeYalms)
    {
        if (maxRangeYalms <= 0f)
            return true;
        return FrameQuery.HitboxDistanceYalms(frame.Player, entity) is { } distance
            && float.IsFinite(distance) && distance <= maxRangeYalms;
    }

    private bool TryCommitPriorityTarget(in EntitySnapshot entity, ulong? current, long now, int priority, out ulong selectedObjectId)
    {
        selectedObjectId = 0;
        if (!targets.TrySetHostileTarget(entity.ObjectId, entity.DataId, current))
            return false;

        selectedObjectId = entity.ObjectId;
        RecordProgrammaticTargetChange(current, entity.ObjectId, now);
        _automaticTarget = (entity.ObjectId, entity.DataId);
        _preserveCurrentUntilMs = now;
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

    private void RecordProgrammaticTargetChange(ulong? previousTarget, ulong? nextTarget, long now)
    {
        _programmaticPreviousTarget = previousTarget;
        _observedTarget = nextTarget;
        _programmaticSwitchUntilMs = now + ProgrammaticSwitchGraceMs;
    }

    private bool IsWithinProgrammaticSwitchGrace(in CombatFrame frame, ulong? current, long now)
    {
        if (_programmaticSwitchUntilMs == 0 || now > _programmaticSwitchUntilMs || current != _programmaticPreviousTarget)
            return false;
        if (current is > 0)
            return true;

        // 从空目标切换到新目标时，仅在期望目标仍存活且有效时视为回写滞后；若目标已离场或退表则立刻重选。
        if (_observedTarget is not { } expectedId || expectedId == 0)
            return false;
        if (!TargetSelection.TryFindEntity(frame, expectedId, out var entity)
            || entity.IsDead != false
            || entity.CurrentHp == 0
            || entity.IsTargetable != true)
        {
            return false;
        }

        return !frame.EnemyList.IsAvailable
            || frame.EnemyList.Entries.IsEmpty
            || frame.EnemyList.Contains(expectedId);
    }

    private bool IsCurrentTargetAliveAndEligible(in CombatFrame frame, ulong currentId, float maxRangeYalms)
    {
        if (_excludedTargets.Contains(currentId) || _blockedTargets.Contains(currentId))
            return false;
        if (!TargetSelection.TryFindEntity(frame, currentId, out var entity))
            return false;
        if (entity.IsDead != false || entity.CurrentHp == 0 || entity.CurrentHp == 1 || entity.IsTargetable != true)
            return false;
        if (maxRangeYalms > 0f
            && (FrameQuery.HitboxDistanceYalms(frame.Player, entity) is not { } distance
                || !float.IsFinite(distance) || distance > maxRangeYalms))
        {
            return false;
        }

        return true;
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

    private bool CanKeepDeepDungeonTarget(in CombatFrame frame, ulong objectId, bool allowUnengaged)
    {
        if (!TargetSelection.TryFindEntity(frame, objectId, out var entity))
            return false;
        if (entity.InCombat == true)
            return true;
        return allowUnengaged && !_blockedTargets.Contains(objectId) && !_excludedTargets.Contains(objectId)
            && EnemyTargetRanker.UnengagedDistance(frame, entity).HasValue
            && _ranker.IsAllowedByDuty(frame, objectId);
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

    private static bool HasHostileEntity(ReadOnlySpan<EntitySnapshot> entities)
    {
        for (var i = 0; i < entities.Length; i++)
        {
            ref readonly var entity = ref entities[i];
            if (entity.Category == CombatEntityCategory.Hostile || entity.IsHostile == true)
                return true;
        }
        return false;
    }

    private bool RefreshExcludedTargets(in CombatFrame frame, TargetSelectorSettings settings)
    {
        _nextExcludedTargets.Clear();
        if (_invincibleStatus?.Invoke() is { } statusIds)
            foreach (ref readonly var status in frame.Statuses.Span)
                if (statusIds.Contains(status.StatusId))
                    _nextExcludedTargets.Add(status.TargetObjectId);
        foreach (ref readonly var entity in frame.Entities.Span)
            if (entity.CurrentHp == 1 || settings.ExcludeIgnoreMarkedTargets && entity.HasIgnoreMarker
                || settings.ExcludeTrainingDummies && entity.IsDummy == true)
                _nextExcludedTargets.Add(entity.ObjectId);
        if (_statusDamageGate is not null && !_dutyRuleTerritories.Contains(frame.Header.TerritoryId))
            _statusDamageGate.CollectBlockedTargets(frame, _nextExcludedTargets);

        if (_excludedTargets.SetEquals(_nextExcludedTargets))
            return false;

        (_excludedTargets, _nextExcludedTargets) = (_nextExcludedTargets, _excludedTargets);
        return true;
    }

    private bool RefreshBlockedTargets(in CombatFrame frame, long now)
    {
        _nextBlockedTargets.Clear();
        foreach (ref readonly var entry in frame.BlockedTargets.Span)
            if (entry.ExpiresAtMs > now)
                _nextBlockedTargets.Add(entry.ObjectId);

        if (_blockedTargets.SetEquals(_nextBlockedTargets))
            return false;

        (_blockedTargets, _nextBlockedTargets) = (_nextBlockedTargets, _blockedTargets);
        return true;
    }
}
