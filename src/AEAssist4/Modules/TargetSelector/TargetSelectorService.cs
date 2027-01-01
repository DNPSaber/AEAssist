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
    private const long ManualSelectionHoldMs = 1_200;
    private const long ProgrammaticSwitchGraceMs = 100;
    private const float RequestedTargetMaxRangeYalms = 30f;
    private const float SelectionRangeYalms = 30f;
    private const float DefaultDirectionalParryHalfAngleRad = MathF.PI * 0.25f;

    private readonly EnemyTargetRanker _ranker = new(MergeDutyRules(dutyRules, builtInCatalog?.Rules), targets.CanAttackUnflaggedBattleNpc);
    private readonly StatusDamageGate? _statusDamageGate = statusDamageGate;
    private readonly HashSet<ulong> _statusGateBypassBuffer = new(8);
    private HashSet<ulong> _excludedTargets = [];
    private HashSet<ulong> _nextExcludedTargets = [];
    private HashSet<ulong> _damageExcludedTargets = [];
    private HashSet<ulong> _nextDamageExcludedTargets = [];
    private HashSet<ulong> _preferredTargets = new(8);
    private HashSet<ulong> _nextPreferredTargets = new(8);
    private HashSet<ulong> _blockedTargets = new(16);
    private HashSet<ulong> _nextBlockedTargets = new(16);
    private HashSet<ulong> _parriedTargets = new(8);
    private HashSet<ulong> _nextParriedTargets = new(8);
    private (uint TerritoryId, ulong RuntimeSessionId, ulong PlayerId)? _scope;
    private ulong? _observedTarget;
    private (ulong ObjectId, uint DataId)? _lastHardEnemy;
    private bool _carriedEnemy;
    private ulong _manualSelectedTargetId;
    private ulong? _programmaticPreviousTarget;
    private long _programmaticSwitchUntilMs;
    private (ulong ObjectId, uint DataId)? _automaticTarget;
    private (ulong ObjectId, uint DataId)? _virtualAttackTarget;
    private bool _lastSelectionIsVirtualTarget;
    private (ulong? ObjectId, bool Ready) _lastExclusiveTargetState;
    private ulong _lastPriorityTargetsFingerprint;
    private readonly PriorityTargetIdentity[] _manualHoldKnownPriorityTargets = new PriorityTargetIdentity[EncounterMechanicSink.MaxPriorityTargets];
    private int _manualHoldKnownPriorityTargetCount;
    private bool _hasManualHoldPrioritySnapshot;
    private readonly ulong[] _manualHoldKnownTimelineFocusKeys = new ulong[16];
    private int _manualHoldKnownTimelineFocusCount;
    private bool _hasManualHoldTimelineFocusSnapshot;
    private (bool AutoSelectEnabled, bool PrioritizeAttackMarkers, TargetSelectorPriority Priority,
        ushort? ActiveFateId, bool InDeepDungeon, bool AllowUnengagedInDeepDungeon, bool WaitingForDuty,
        bool TimelineSuspended, bool ExternalSuspended, TimelineTargetPriority TimelinePriority,
        TimelineTargetSwitchPolicy TimelineSwitchPolicy, float TimelineSwitchMaxRangeYalms,
        bool AttackEnemiesWhileTargetingAlly, bool ScriptedTargetsOnly) _strategy;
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
    private SmartTargetScene? _lastScene;

    public ulong PendingForcedTargetId { get; private set; }
    public bool LastSwitchTriggeredByDutyRule => _lastSwitchTriggeredByDutyRule;
    public string? LastSwitchDutyRuleNameKey => _lastSwitchDutyRuleNameKey;
    public bool LastSelectionIsVirtualTarget => _lastSelectionIsVirtualTarget;
    public bool IsExternalAutoTargetSuspended => _externalAutoTargetSuspended;
    public TargetSelectorRuntimeState RuntimeState => new(
        _externalAutoTargetSuspended,
        _timelineAutoTargetSuspended,
        _lastScene?.ToString() ?? "None",
        _automaticTarget?.ObjectId ?? 0UL,
        _virtualAttackTarget?.ObjectId ?? 0UL,
        _lastSelectionIsVirtualTarget,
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
        _lastHardEnemy = null;
    }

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
        _lastSelectionIsVirtualTarget = false;
        var inDeepDungeon = frame.Encounter.InDeepDungeon == true;
        // 通用副本等待起始圈解开。深层迷宫检查敌人自身的进战状态。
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
            _scope = null;
            _lastHardEnemy = null;
            _timelineRequestedTargetId = 0;
            _timelineRequestedTargetExpiresAtMs = 0;
            _excludedTargets.Clear();
            _damageExcludedTargets.Clear();
            _preferredTargets.Clear();
            _blockedTargets.Clear();
            _parriedTargets.Clear();
            _manualSelectedTargetId = 0UL;
            _virtualAttackTarget = null;
            _lastExclusiveTargetState = default;
            _lastPriorityTargetsFingerprint = 0UL;
            ClearManualHoldPrioritySnapshot();
            _aoeDecision = default;
            _aoeHostileCount = 0;
            _lastScene = null;
            return false;
        }

        var scope = (frame.Header.TerritoryId, frame.Header.RuntimeSessionId, frame.Player.ObjectId);
        var now = frame.Header.SampledAtMs;
        var realCurrent = frame.CurrentTarget.ObjectId;
        var current = realCurrent;

        if (activePrioritySource?.SuppressActions == true)
        {
            _virtualAttackTarget = null;
            _lastHardEnemy = null;
            return false;
        }
        PriorityTargetSpec singlePrioritySpec = default;
        ReadOnlySpan<PriorityTargetSpec> prioritySpecs = default;
        var priorityFingerprint = 0UL;
        if (settings.Enabled)
        {
            if (activePrioritySource is { PriorityTargetCount: > 0 })
            {
                prioritySpecs = activePrioritySource.PriorityTargets;
                priorityFingerprint = activePrioritySource.PriorityTargetsFingerprint;
            }
            else if (mechanicsHints?.LatestPriorityTarget is { } fallbackSpec)
            {
                singlePrioritySpec = fallbackSpec;
                prioritySpecs = MemoryMarshal.CreateReadOnlySpan(ref singlePrioritySpec, 1);
                priorityFingerprint = EncounterMechanicSink.ComputeSinglePriorityTargetFingerprint(in singlePrioritySpec);
            }
        }

        if (_scope != scope)
        {
            _excludedTargets.Clear();
            _damageExcludedTargets.Clear();
            _preferredTargets.Clear();
            _blockedTargets.Clear();
            _parriedTargets.Clear();
            if (_scope is not null)
            {
                _timelineRequestedTargetId = 0;
                _timelineRequestedTargetExpiresAtMs = 0;
            }
            _scope = scope;
            _observedTarget = current;
            _lastHardEnemy = null;
            _manualSelectedTargetId = 0UL;
            _programmaticPreviousTarget = null;
            _programmaticSwitchUntilMs = 0;
            _automaticTarget = null;
            _virtualAttackTarget = null;
            _lastExclusiveTargetState = default;
            _lastPriorityTargetsFingerprint = 0UL;
            ClearManualHoldPrioritySnapshot();
            _nextEvaluationAtMs = now;
            _preserveCurrentUntilMs = now;
            _aoeDecision = default;
            _aoeHostileCount = 0;
        }

        var inCombat = (frame.Encounter.InCombat ?? frame.Player.InCombat) == true;
        // Neutral duty targets may be protected even before combat starts; refresh before KeepCurrentTarget early return
        // so IsDamageExcluded stays current for secondary DoT / AoE filtering even when auto-switching is held.
        var exclusionsChanged = false;
        _nextBlockedTargets.Clear();
        if (inCombat || HasHostileOrInvincibleEntity(frame.Entities.Span))
        {
            // 排除目标变化后立即重评硬目标和上一发 AoE 的覆盖范围。
            exclusionsChanged = RefreshExcludedTargets(frame, settings);
        }
        else if (_excludedTargets.Count > 0 || _preferredTargets.Count > 0 || _damageExcludedTargets.Count > 0)
        {
            _excludedTargets.Clear();
            _damageExcludedTargets.Clear();
            _preferredTargets.Clear();
            exclusionsChanged = true;
        }

        var blockedChanged = RefreshBlockedTargets(frame, now);
        var directionalParries = activePrioritySource is not null ? activePrioritySource.DirectionalParries : default;
        var parriedChanged = RefreshParriedTargets(in frame, directionalParries);

        var previousEnemy = _lastHardEnemy;
        _lastHardEnemy = scriptedTargetsOnly && inCombat && settings.AttackEnemiesWhileTargetingAlly
            && realCurrent is > 0 and var actualId
            && TargetSelection.TryFindEntity(in frame, actualId, out var actual)
            && actual.IsHostile == true && actual.Category == CombatEntityCategory.Hostile
            ? (actual.ObjectId, actual.DataId) : null;
        var useVirtualTarget = settings.Enabled
            && settings.AttackEnemiesWhileTargetingAlly
            && realCurrent is > 0
            && IsAllyHardTarget(in frame, realCurrent.Value);
        if (useVirtualTarget)
        {
            // Only inherit a real observation, never an optimistic programmatic switch.
            var prior = scriptedTargetsOnly ? previousEnemy?.ObjectId : _observedTarget;
            if (_virtualAttackTarget is null
                && prior is > 0 and var prevHardId
                && !IsAllyHardTarget(in frame, prevHardId)
                && TargetSelection.TryFindEntity(frame, prevHardId, out var prevEntity)
                && (!scriptedTargetsOnly || previousEnemy?.DataId == prevEntity.DataId)
                && IsEligibleTarget(in frame, in prevEntity)
                && ((prevEntity.Category == CombatEntityCategory.Hostile && prevEntity.IsHostile == true)
                    || _ranker.IsMechanicTargetEntity(in frame, in prevEntity))
                && IsWithinRange(in frame, in prevEntity, SelectionRangeYalms))
            {
                _virtualAttackTarget = (prevEntity.ObjectId, prevEntity.DataId);
                _carriedEnemy = scriptedTargetsOnly;
            }

            // 队友之间切换硬目标不清空虚拟敌对目标，也不触发手动切敌保护。
            _observedTarget = realCurrent;
            _manualSelectedTargetId = 0UL;
            _programmaticPreviousTarget = null;
            _programmaticSwitchUntilMs = 0;
            _automaticTarget = null;
            _preserveCurrentUntilMs = now;
            ClearManualHoldPrioritySnapshot();

            if (_virtualAttackTarget is { } activeVirtual && !IsVirtualTargetRetainable(in frame, activeVirtual))
            {
                _virtualAttackTarget = null;
                _nextEvaluationAtMs = now;
                _aoeDecision = default;
                _aoeHostileCount = 0;
            }
        }
        else
        {
            _carriedEnemy = false;
            _virtualAttackTarget = null;
            if (realCurrent != _observedTarget)
            {
                // 客户端目标状态回写可能滞后 1–2 帧：在短暂同步宽限窗内仍观测到切换前的旧目标时，
                // 不误判为玩家手动切目标，避免清空自动状态并绕过 150ms 节流造成 8ms 内重复切目标。
                if (IsWithinProgrammaticSwitchGrace(in frame, realCurrent, now))
                {
                    // 等待客户端回写确认；保留 _observedTarget、_automaticTarget 与节流截止时刻。
                }
                else
                {
                    _observedTarget = realCurrent;
                    _manualSelectedTargetId = realCurrent is > 0 ? realCurrent.Value : 0UL;
                    _programmaticPreviousTarget = null;
                    _programmaticSwitchUntilMs = 0;
                    _automaticTarget = null;
                    _preserveCurrentUntilMs = realCurrent is > 0 ? now + ManualSelectionHoldMs : now;
                    // 记录手动选敌瞬间已存在的机制优先目标与时间轴 focus 集合（零分配）：
                    // 仅当此后新刷出当时尚未在表中的 priority > 0 目标或新波次 focus 时打破手动锁定。
                    if (realCurrent is > 0)
                    {
                        CaptureManualHoldPrioritySnapshot(prioritySpecs);
                        CaptureManualHoldTimelineFocusSnapshot(
                            (_explicitTimelineSchedule ?? timeline?.Current)?.Targets,
                            frame.Encounter.CombatElapsedMs);
                    }
                    else
                    {
                        ClearManualHoldPrioritySnapshot();
                    }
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
        }

        current = useVirtualTarget ? _virtualAttackTarget?.ObjectId : realCurrent;
        var evalFrame = useVirtualTarget
            ? frame with
            {
                CurrentTarget = new CurrentTargetSnapshot(current),
                Player = frame.Player with { CurrentTargetObjectId = current }
            }
            : frame;

        var priorityTargetsChanged = priorityFingerprint != _lastPriorityTargetsFingerprint;
        _lastPriorityTargetsFingerprint = priorityFingerprint;
        var isNewPriorityTargetSinceManual = HasNewPriorityTargetSinceManual(prioritySpecs);

        if (waitingForDuty && !SmartTargetContext.IsFieldTreasureHuntArea(frame))
        {
            _virtualAttackTarget = null;
            _nextEvaluationAtMs = now;
            _aoeDecision = default;
            _aoeHostileCount = 0;
            _lastScene = null;
            return false;
        }

        if (!settings.Enabled)
            _automaticTarget = null;

        var provider = (canScoreAoe, canScoreAoe ? epoch : 0);
        var allowUnengaged = inDeepDungeon && settings.AllowUnengagedInDeepDungeon;
        var strategy = (settings.Enabled, settings.PrioritizeAttackMarkers, settings.Priority,
            frame.Encounter.ActiveFateId, inDeepDungeon, allowUnengaged, waitingForDuty,
            _timelineAutoTargetSuspended, _externalAutoTargetSuspended, _timelinePriorityOverride,
            _timelineSwitchPolicy, _timelineSwitchMaxRangeYalms, settings.AttackEnemiesWhileTargetingAlly, scriptedTargetsOnly);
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
        var lockedTargetReplacementRule = keepCurrentHardTarget && settings.Enabled && inCombat
            && now >= _preserveCurrentUntilMs && !_timelineAutoTargetSuspended && !_externalAutoTargetSuspended
            && activePrioritySource?.ForbidAllTargets != true
            && mechanicsHints is not { IsMechanicsSolverActive: true, ForbidAllTargets: true }
            ? _ranker.GetLockedTargetReplacementRule(in evalFrame) : null;
        if (keepCurrentHardTarget && lockedTargetReplacementRule is null && !canScoreAoe && !hasActiveRequestedTarget)
        {
            if (!prioritySpecs.IsEmpty
                && TryResolveBestPriorityTarget(in evalFrame, prioritySpecs, directionalParries, out var spec, out var target))
                PublishPriorityHint(current, in spec, in target);
            if (settings.Enabled && _ranker.GetExclusiveTarget(evalFrame) is { } exclusive)
                PublishExclusiveHint(in evalFrame, current, exclusive);
            return useVirtualTarget && ReturnVirtualTarget(in evalFrame, out selectedObjectId);
        }

        var switchPolicy = _timelineSwitchPolicy;
        var gazeActive = frame.WorldHints.ForbiddenDirectionsActive
            || (activePrioritySource?.ForbiddenDirectionsActive ?? false);
        var currentId = current ?? 0UL;
        var (_, currentInvalidOrUndamageable, currentParryBlocked) =
            InspectCurrentTarget(in evalFrame, current, directionalParries);
        var requestedEntity = default(EntitySnapshot);
        var eligibleRequest = hasActiveRequestedTarget && settings.Enabled
            && TargetSelection.TryFindEntity(evalFrame, _timelineRequestedTargetId, out requestedEntity)
            && IsEligibleTarget(in evalFrame, in requestedEntity)
            && (!scriptedTargetsOnly || requestedEntity is { Category: CombatEntityCategory.Hostile, IsHostile: true }
                || _ranker.IsMechanicTargetEntity(in evalFrame, in requestedEntity))
            && !_parriedTargets.Contains(requestedEntity.ObjectId)
            && IsWithinRange(in evalFrame, in requestedEntity, RequestedTargetMaxRangeYalms);
        // 立即解除失效的目标锁定，请求过期前仍可重试。
        if (settings.Enabled && hasActiveRequestedTarget && current == _timelineRequestedTargetId && !eligibleRequest)
            currentInvalidOrUndamageable = true;
        if (eligibleRequest && current != _timelineRequestedTargetId)
            PendingForcedTargetId = _timelineRequestedTargetId;
        var currentUrgentSwitch = !settings.KeepCurrentTarget && (currentInvalidOrUndamageable || currentParryBlocked);
        var currentAliveAndEligible = current is > 0
            && !currentInvalidOrUndamageable
            && !currentParryBlocked
            && IsCurrentTargetAliveAndEligible(in evalFrame, currentId, 0f);
        if (_manualSelectedTargetId != 0UL && (_manualSelectedTargetId != currentId || !currentAliveAndEligible))
            _manualSelectedTargetId = 0UL;
        var deferSwitchForCast = switchPolicy is TimelineTargetSwitchPolicy.WaitCastEnd or TimelineTargetSwitchPolicy.LazyTurret
            && evalFrame.Player.IsCasting == true
            && currentAliveAndEligible;
        var gazeDefer = switchPolicy is TimelineTargetSwitchPolicy.WaitCastEnd or TimelineTargetSwitchPolicy.LazyTurret
            && gazeActive
            && currentAliveAndEligible;
        var deferNormalSwitch = deferSwitchForCast || gazeDefer;
        var effectiveMaxRange = _timelineSwitchMaxRangeYalms > 0f
            ? MathF.Min(SelectionRangeYalms, _timelineSwitchMaxRangeYalms)
            : SelectionRangeYalms;

        // 机制多槽优先目标分级仲裁（0ms 节流直通）：
        // >=1000 灭团级立即强切（含读条中）；
        // 1..999 机制优先目标（含 AddsPriorityComponent 默认 10）非读条态打破 LazyTurret 与 150ms 节流，读条中仍遵守 WaitCastEnd，
        //        新刷入目标或当前目标不可伤时打破 1200ms 手动锁定；
        // <=0 软建议，严格遵守软策略与 LazyTurret。
        var blockRankerSwitch = false;
        if (lockedTargetReplacementRule is null && !prioritySpecs.IsEmpty
            && TryResolveBestPriorityTarget(in evalFrame, prioritySpecs, directionalParries, out var prioritySpec, out var priorityEntity))
        {
            var priority = prioritySpec.Priority;
            var onPriorityTarget = current == priorityEntity.ObjectId;
            PublishPriorityHint(current, in prioritySpec, in priorityEntity);
            var manualHoldAllowsPriority = now >= _preserveCurrentUntilMs
                || isNewPriorityTargetSinceManual
                || currentInvalidOrUndamageable
                || currentParryBlocked;

            if (priority >= 1000)
            {
                if (onPriorityTarget)
                {
                    blockRankerSwitch = true;
                    if (!canScoreAoe)
                        return useVirtualTarget && ReturnVirtualTarget(in evalFrame, out selectedObjectId);
                }
                else if (gazeActive && currentAliveAndEligible
                    && (evalFrame.WorldHints.MaxCastTimeMs != 0 || !evalFrame.HoldCasts))
                {
                    _nextEvaluationAtMs = now;
                    blockRankerSwitch = true;
                    if (!canScoreAoe)
                        return useVirtualTarget && ReturnVirtualTarget(in evalFrame, out selectedObjectId);
                }
                else if (keepCurrentHardTarget)
                {
                    blockRankerSwitch = true;
                    if (!canScoreAoe)
                        return useVirtualTarget && ReturnVirtualTarget(in evalFrame, out selectedObjectId);
                }
                else if (useVirtualTarget)
                {
                    return TryCommitVirtualTarget(in priorityEntity, current, now, "virtual_mechanics_priority", out selectedObjectId);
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
            else if (priority > 0)
            {
                var allowedBySuspension = priority >= 100 || (!_timelineAutoTargetSuspended && !_externalAutoTargetSuspended);
                if (allowedBySuspension)
                {
                    if (onPriorityTarget)
                    {
                        blockRankerSwitch = true;
                        if (!canScoreAoe)
                            return useVirtualTarget && ReturnVirtualTarget(in evalFrame, out selectedObjectId);
                    }
                    else if (deferSwitchForCast || (priority >= 100 && evalFrame.Player.IsCasting == true && currentAliveAndEligible))
                    {
                        _nextEvaluationAtMs = now;
                        blockRankerSwitch = true;
                        if (!canScoreAoe)
                            return useVirtualTarget && ReturnVirtualTarget(in evalFrame, out selectedObjectId);
                    }
                    else if (gazeDefer)
                    {
                        _nextEvaluationAtMs = now;
                        blockRankerSwitch = true;
                        if (!canScoreAoe)
                            return useVirtualTarget && ReturnVirtualTarget(in evalFrame, out selectedObjectId);
                    }
                    else if (keepCurrentHardTarget)
                    {
                        blockRankerSwitch = true;
                        if (!canScoreAoe)
                            return useVirtualTarget && ReturnVirtualTarget(in evalFrame, out selectedObjectId);
                    }
                    else if (manualHoldAllowsPriority)
                    {
                        if (useVirtualTarget)
                            return TryCommitVirtualTarget(in priorityEntity, current, now, "virtual_mechanics_priority", out selectedObjectId);
                        if (TryCommitPriorityTarget(in priorityEntity, current, now, priority, out selectedObjectId))
                            return true;
                        blockRankerSwitch = true;
                    }
                    else
                    {
                        // 玩家在该机制目标已存在后主动手动切离：在剩余手动宽限期内暂不抢回。
                        blockRankerSwitch = true;
                    }
                }
            }
            else if (!_timelineAutoTargetSuspended && !_externalAutoTargetSuspended)
            {
                if (onPriorityTarget)
                {
                    blockRankerSwitch = true;
                    if (!canScoreAoe)
                        return useVirtualTarget && ReturnVirtualTarget(in evalFrame, out selectedObjectId);
                }
                else if (deferNormalSwitch)
                {
                    _nextEvaluationAtMs = now;
                    blockRankerSwitch = true;
                    if (!canScoreAoe)
                        return useVirtualTarget && ReturnVirtualTarget(in evalFrame, out selectedObjectId);
                }
                else if (keepCurrentHardTarget)
                {
                    blockRankerSwitch = true;
                    if (!canScoreAoe)
                        return useVirtualTarget && ReturnVirtualTarget(in evalFrame, out selectedObjectId);
                }
                else if (manualHoldAllowsPriority
                    && IsWithinRange(in evalFrame, in priorityEntity, effectiveMaxRange)
                    && !(switchPolicy == TimelineTargetSwitchPolicy.LazyTurret
                        && currentAliveAndEligible
                        && IsCurrentTargetAliveAndEligible(in evalFrame, currentId, effectiveMaxRange)))
                {
                    if (useVirtualTarget)
                        return TryCommitVirtualTarget(in priorityEntity, current, now, "virtual_mechanics_priority", out selectedObjectId);
                    if (TryCommitPriorityTarget(in priorityEntity, current, now, priority, out selectedObjectId))
                        return true;
                }
            }
        }

        // 时间轴显式目标仲裁槽：尊重无敌/不可选/视线阻挡/手动宽限期，独立于自动选敌暂缓生效。
        if (lockedTargetReplacementRule is null && !blockRankerSwitch && eligibleRequest && now >= _preserveCurrentUntilMs)
        {
            if (current == _timelineRequestedTargetId)
            {
                if (!canScoreAoe)
                    return useVirtualTarget && ReturnVirtualTarget(in evalFrame, out selectedObjectId);
            }
            else if (deferNormalSwitch)
            {
                _nextEvaluationAtMs = now;
                if (!canScoreAoe)
                    return useVirtualTarget && ReturnVirtualTarget(in evalFrame, out selectedObjectId);
            }
            else if (keepCurrentHardTarget)
            {
                if (!canScoreAoe)
                    return useVirtualTarget && ReturnVirtualTarget(in evalFrame, out selectedObjectId);
            }
            else if (useVirtualTarget)
            {
                return TryCommitVirtualTarget(in requestedEntity, current, now, "virtual_timeline_request", out selectedObjectId);
            }
            else if (TryCommitTimelineRequestedTarget(in requestedEntity, current, now, out selectedObjectId))
            {
                return true;
            }
        }

        var currentBlocked = !settings.KeepCurrentTarget && current is > 0 && _blockedTargets.Contains(currentId);
        var aoeTargetBlocked = _aoeDecision.IsValid && _blockedTargets.Contains(_aoeDecision.ObjectId);
        var trackedTarget = useVirtualTarget ? _virtualAttackTarget : _automaticTarget;
        var automaticTargetDisengaged = inDeepDungeon && !settings.KeepCurrentTarget
            && trackedTarget is { } tracked && tracked.ObjectId == current
            && !CanKeepDeepDungeonTarget(evalFrame, tracked.ObjectId, allowUnengaged);
        var liveHostileCount = canScoreAoe ? CountLiveHostileEntities(evalFrame.Entities.Span) : 0;
        var aoeDecisionStale = _aoeDecision.IsValid
            && (liveHostileCount < _aoeHostileCount
                || liveHostileCount <= 1
                || !IsCachedAoeActionReady(evalFrame, _aoeDecision.ActionKey));
        var exclusiveTargetId = settings.Enabled ? _ranker.GetExclusiveTarget(evalFrame) : null;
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
        // 新刷优先目标、独占目标变化、当前目标死亡/无敌/1HP/不可选中/LoS 遮挡/正面定向格挡、排除变化或 AoE 决策失效时 0ms 直通重评。
        var bypassThrottle = _ranker.RefreshScriptTargets(in evalFrame) || exclusionsChanged
            || blockedChanged
            || parriedChanged
            || exclusiveTargetChanged
            || priorityTargetsChanged
            || currentUrgentSwitch
            || currentBlocked
            || aoeTargetBlocked
            || automaticTargetDisengaged
            || aoeDecisionStale;
        if (!bypassThrottle && now < _nextEvaluationAtMs
            && (!_aoeDecision.IsValid
                || (!inDeepDungeon || IsEngaged(evalFrame, _aoeDecision.ObjectId))
                    && _ranker.IsAllowedByDuty(evalFrame, _aoeDecision.ObjectId)))
        {
            if (_aoeDecision.IsValid && TargetSelection.Admit(evalFrame, _aoeDecision.ObjectId) == TargetAdmission.Admitted)
                aoeDecision = _aoeDecision;
            return useVirtualTarget && ReturnVirtualTarget(in evalFrame, out selectedObjectId);
        }

        _nextEvaluationAtMs = now + EvaluationIntervalMs;
        _aoeDecision = default;
        _aoeHostileCount = 0;
        var context = SmartTargetContext.Resolve(evalFrame);
        _lastScene = context.Scene;
        var timelineTargets = (_explicitTimelineSchedule ?? timeline?.Current)?.Targets;
        var priorityOverride = scriptedTargetsOnly && timelineTargets is { Count: > 0 }
            ? null
            : MapTimelinePriority(_timelinePriorityOverride);
        // 手动点选保留仅压制同级常规目标切换，当前目标已死/无敌/1HP/不可伤/被定向格挡时不阻塞强制切火。
        var preserveManualTarget = now < _preserveCurrentUntilMs && !currentUrgentSwitch;
        var hasNewTimelineFocus = HasNewTimelineFocusSinceManual(timelineTargets, evalFrame.Encounter.CombatElapsedMs);
        var suppressTimelineFocusOverride = _manualSelectedTargetId != 0UL
            && _manualSelectedTargetId == currentId
            && currentAliveAndEligible
            && !hasNewTimelineFocus;
        var ranked = _ranker.Pick(evalFrame, settings, preserveCurrent: preserveManualTarget,
            out aoeDecision, out var triggeredDutyRule, canScoreAoe ? aoe : null, epoch, _excludedTargets, context, treasureHuntOnly: waitingForDuty,
            automaticTargetId: trackedTarget?.ObjectId,
            timelineTargets: timelineTargets,
            priorityOverride: priorityOverride,
            blockedTargets: _blockedTargets,
            parriedTargets: _parriedTargets.Count > 0 ? _parriedTargets : null,
            preferredTargets: _preferredTargets.Count > 0 ? _preferredTargets : null,
            suppressTimelineFocusOverride: suppressTimelineFocusOverride,
            lockedTargetReplacementRule: lockedTargetReplacementRule,
            scriptedTargetsOnly: scriptedTargetsOnly,
            allowBossAcquisition: current is not > 0 || currentUrgentSwitch);
        _aoeDecision = aoeDecision;
        _aoeHostileCount = aoeDecision.IsValid ? liveHostileCount : 0;
        if (!settings.Enabled || _timelineAutoTargetSuspended || _externalAutoTargetSuspended)
            return useVirtualTarget && ReturnVirtualTarget(in evalFrame, out selectedObjectId);
        if (blockRankerSwitch)
            return useVirtualTarget && ReturnVirtualTarget(in evalFrame, out selectedObjectId);
        if (lockedTargetReplacementRule is null && eligibleRequest && current == _timelineRequestedTargetId)
            return useVirtualTarget && ReturnVirtualTarget(in evalFrame, out selectedObjectId);

        if (deferNormalSwitch)
        {
            _nextEvaluationAtMs = now;
            return useVirtualTarget && ReturnVirtualTarget(in evalFrame, out selectedObjectId);
        }

        if (ranked is not { } candidate)
        {
            // 没有替代目标时，只释放选择器自己留下的已被排除或超出活动范围的目标。
            if (settings.KeepCurrentTarget || trackedTarget is not { } automatic || automatic.ObjectId != current)
                return useVirtualTarget && ReturnVirtualTarget(in evalFrame, out selectedObjectId);

            var excluded = automaticTargetDisengaged || _excludedTargets.Contains(automatic.ObjectId)
                || _ranker.GetExclusiveTarget(evalFrame) is { } required && required != automatic.ObjectId
                || context.Scene == SmartTargetScene.Field && evalFrame.EnemyList.IsAvailable && !evalFrame.EnemyList.Contains(automatic.ObjectId)
                    && (!TargetSelection.TryFindEntity(evalFrame, automatic.ObjectId, out var fieldTarget)
                        || !SmartTargetContext.CanSelectUnlistedFieldTarget(evalFrame, fieldTarget))
                || (context.Scene is SmartTargetScene.Fate or SmartTargetScene.Hunt
                    && TargetSelection.TryFindEntity(evalFrame, automatic.ObjectId, out var entity)
                    && !SmartTargetContext.IsFieldTreasureHuntEnemy(evalFrame, entity)
                    && !context.Allows(evalFrame, entity));
            if (!excluded)
                return useVirtualTarget && ReturnVirtualTarget(in evalFrame, out selectedObjectId);

            if (useVirtualTarget)
            {
                _virtualAttackTarget = null;
                _lastSelectionIsVirtualTarget = false;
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
            && candidate.ObjectId != lazyCurrentId
            && !currentUrgentSwitch)
        {
            var isExclusiveSwitch = _ranker.GetExclusiveTarget(evalFrame) is { } exclusiveId
                && exclusiveId == candidate.ObjectId;
            if (!isExclusiveSwitch && IsCurrentTargetAliveAndEligible(in evalFrame, lazyCurrentId, effectiveMaxRange))
                return useVirtualTarget && ReturnVirtualTarget(in evalFrame, out selectedObjectId);
        }

        if (useVirtualTarget)
        {
            _lastSwitchTriggeredByDutyRule = triggeredDutyRule is not null;
            _lastSwitchDutyRuleNameKey = triggeredDutyRule?.Info?.NameKey;
            return TryCommitVirtualTarget(in candidate, current, now, "virtual_select", out selectedObjectId);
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
        ClearManualHoldPrioritySnapshot();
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

    private bool IsAllyHardTarget(in CombatFrame frame, ulong objectId)
    {
        if (objectId == 0)
            return false;
        if (objectId == frame.Player.ObjectId)
            return true;
        if (!TargetSelection.TryFindEntity(frame, objectId, out var entity))
            return IsPartyMember(in frame, objectId);
        if (entity.Category is not (CombatEntityCategory.PartyMember or CombatEntityCategory.Friendly))
            return false;
        if (entity.IsHostile == true)
            return false;
        if (_ranker.IsMechanicTargetEntity(in frame, in entity))
            return false;
        // 无敌对标志但客户端判定可攻击的战斗 NPC 属于机制/敌对目标，不按友方硬目标保留。
        if (entity.IsPlayerCharacter != true
            && entity.BattleNpcNameId is not null
            && entity.IsDead == false && entity.CurrentHp is > 1 && entity.IsTargetable == true
            && targets.CanAttackUnflaggedBattleNpc(objectId, entity.DataId))
            return false;
        return true;
    }

    private void PublishPriorityHint(ulong? current, in PriorityTargetSpec spec, in EntitySnapshot target)
    {
        if (spec.Priority > 0 && (spec.Priority >= 100 || (!_timelineAutoTargetSuspended && !_externalAutoTargetSuspended)))
            PendingForcedTargetId = current == target.ObjectId ? 0 : target.ObjectId;
    }

    private void PublishExclusiveHint(in CombatFrame frame, ulong? current, ulong forcedId)
    {
        if (forcedId != current && TargetSelection.TryFindEntity(in frame, forcedId, out var forced)
            && IsEligibleTarget(in frame, in forced) && !_parriedTargets.Contains(forcedId)
            && IsWithinRange(in frame, in forced, SelectionRangeYalms))
            PendingForcedTargetId = forcedId;
    }

    private bool IsVirtualTargetRetainable(in CombatFrame frame, (ulong ObjectId, uint DataId) virtualTarget)
    {
        if (!TargetSelection.TryFindEntity(frame, virtualTarget.ObjectId, out var entity))
            return false;
        if (entity.DataId != virtualTarget.DataId)
            return false;
        if (!IsEligibleTarget(in frame, in entity) || _parriedTargets.Contains(entity.ObjectId)
            || !IsWithinRange(in frame, in entity, SelectionRangeYalms))
            return false;
        if (!_carriedEnemy)
            return true;
        return (frame.Encounter.InCombat ?? frame.Player.InCombat) == true
            && entity is { Category: CombatEntityCategory.Hostile, IsHostile: true }
            && (frame.EnemyList.IsAvailable ? frame.EnemyList.Contains(entity.ObjectId) : entity.InCombat == true);
    }

    private bool ReturnVirtualTarget(in CombatFrame evalFrame, out ulong selectedObjectId)
    {
        if (_virtualAttackTarget is { } active && IsVirtualTargetRetainable(in evalFrame, active))
        {
            _lastSelectionIsVirtualTarget = true;
            selectedObjectId = active.ObjectId;
            return true;
        }
        _virtualAttackTarget = null;
        _lastSelectionIsVirtualTarget = false;
        selectedObjectId = 0;
        return false;
    }

    private bool TryCommitVirtualTarget(
        in EntitySnapshot entity,
        ulong? previousVirtualId,
        long now,
        string logKind,
        out ulong selectedObjectId)
    {
        _carriedEnemy = false;
        _virtualAttackTarget = (entity.ObjectId, entity.DataId);
        _preserveCurrentUntilMs = now;
        ClearManualHoldPrioritySnapshot();
        _lastSelectionIsVirtualTarget = true;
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
        RecordProgrammaticTargetChange(current, entity.ObjectId, now);
        _automaticTarget = (entity.ObjectId, entity.DataId);
        _preserveCurrentUntilMs = now;
        ClearManualHoldPrioritySnapshot();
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
        PriorityTargetSpec bestSpec = default;
        EntitySnapshot bestEntity = default;

        var hasParriedFallback = false;
        var bestParriedPriority = int.MinValue;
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
                    if (!hasParriedFallback || spec.Priority > bestParriedPriority)
                    {
                        hasParriedFallback = true;
                        bestParriedPriority = spec.Priority;
                        parriedFallbackSpec = spec;
                        parriedFallbackEntity = parriedCandidate;
                    }
                    else if (spec.Priority == bestParriedPriority && currentId != 0UL && parriedCandidate.ObjectId == currentId)
                    {
                        parriedFallbackSpec = spec;
                        parriedFallbackEntity = parriedCandidate;
                    }
                }
                continue;
            }

            if (!hasBest || spec.Priority > bestPriority)
            {
                hasBest = true;
                bestPriority = spec.Priority;
                bestSpec = spec;
                bestEntity = resolved;
                if (currentId != 0UL && resolved.ObjectId == currentId)
                    break;
            }
            else if (spec.Priority == bestPriority && currentId != 0UL && resolved.ObjectId == currentId)
            {
                bestSpec = spec;
                bestEntity = resolved;
                break;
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
                if (skipParried && IsBlockedByDirectionalParry(in frame, in entity, directionalParries))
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

            if (skipParried && IsBlockedByDirectionalParry(in frame, in candidate, directionalParries))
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
        return !_excludedTargets.Contains(entity.ObjectId)
            && !_blockedTargets.Contains(entity.ObjectId)
            && _ranker.IsAllowedByDuty(frame, entity.ObjectId);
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
        ClearManualHoldPrioritySnapshot();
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
        _manualSelectedTargetId = 0UL;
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

    private static bool HasHostileOrInvincibleEntity(ReadOnlySpan<EntitySnapshot> entities)
    {
        for (var i = 0; i < entities.Length; i++)
        {
            ref readonly var entity = ref entities[i];
            if (entity.Category == CombatEntityCategory.Hostile || entity.IsHostile == true || entity.IsInvincible)
                return true;
        }
        return false;
    }

    public bool IsDamageExcluded(in CombatFrame frame, in EntitySnapshot entity)
    {
        var id = entity.ObjectId;
        if (id == 0UL || id == frame.Player.ObjectId || entity.IsInvincible || entity.IsHostile != true)
            return false;
        if (_damageExcludedTargets.Contains(id))
            return true;
        return !_ranker.IsAllowedByDuty(in frame, id);
    }

    private bool RefreshExcludedTargets(in CombatFrame frame, TargetSelectorSettings settings)
    {
        _nextExcludedTargets.Clear();
        _nextDamageExcludedTargets.Clear();
        _nextPreferredTargets.Clear();
        foreach (ref readonly var entity in frame.Entities.Span)
        {
            // Temporary blocks allow a switch, but never clear the target on their own.
            if (entity.IsInvincible)
                _nextBlockedTargets.Add(entity.ObjectId);
            if (entity.CurrentHp == 1)
            {
                _nextExcludedTargets.Add(entity.ObjectId);
                _nextDamageExcludedTargets.Add(entity.ObjectId);
            }
            else if (settings.ExcludeIgnoreMarkedTargets && entity.HasIgnoreMarker
                || settings.ExcludeTrainingDummies && entity.IsDummy == true)
            {
                _nextExcludedTargets.Add(entity.ObjectId);
            }
        }
        if (_statusDamageGate is not null)
        {
            _statusGateBypassBuffer.Clear();
            _statusDamageGate.CollectTargetGates(frame, _statusGateBypassBuffer, _nextPreferredTargets);
            foreach (var candidateId in _statusGateBypassBuffer)
            {
                if (TargetSelection.TryFindEntity(frame, candidateId, out var candidateEntity)
                    && _ranker.ShouldBypassStatusDamageGate(in frame, in candidateEntity))
                {
                    continue;
                }
                _nextExcludedTargets.Add(candidateId);
                _nextDamageExcludedTargets.Add(candidateId);
            }
        }
        if (mechanicsHints is { IsMechanicsSolverActive: true })
        {
            CollectMechanicsForbiddenTargets(in frame, mechanicsHints.ForbidAllTargets, mechanicsHints.LatestForbiddenTargets);
        }
        var activePrioritySource = priorityTargetSource ?? ((object?)mechanicsHints as IMechanicPriorityTargetSource);
        if (activePrioritySource is not null)
        {
            CollectMechanicsForbiddenTargets(in frame, activePrioritySource.ForbidAllTargets, activePrioritySource.ForbiddenTargets);
        }
        if (_nextPreferredTargets.Count > 0 && _nextExcludedTargets.Count > 0)
        {
            foreach (var excludedId in _nextExcludedTargets)
                _nextPreferredTargets.Remove(excludedId);
        }

        var excludedChanged = !_excludedTargets.SetEquals(_nextExcludedTargets);
        if (excludedChanged)
            (_excludedTargets, _nextExcludedTargets) = (_nextExcludedTargets, _excludedTargets);

        if (!_damageExcludedTargets.SetEquals(_nextDamageExcludedTargets))
            (_damageExcludedTargets, _nextDamageExcludedTargets) = (_nextDamageExcludedTargets, _damageExcludedTargets);

        var preferredChanged = !_preferredTargets.SetEquals(_nextPreferredTargets);
        if (preferredChanged)
            (_preferredTargets, _nextPreferredTargets) = (_nextPreferredTargets, _preferredTargets);

        return excludedChanged || preferredChanged;
    }

    private void CollectMechanicsForbiddenTargets(
        in CombatFrame frame,
        bool forbidAll,
        ReadOnlySpan<PriorityTargetSpec> forbidden)
    {
        var entities = frame.Entities.Span;
        if (forbidAll)
        {
            for (var i = 0; i < entities.Length; i++)
            {
                ref readonly var entity = ref entities[i];
                if (entity.Category == CombatEntityCategory.Hostile || entity.IsHostile == true)
                {
                    _nextExcludedTargets.Add(entity.ObjectId);
                    _nextDamageExcludedTargets.Add(entity.ObjectId);
                }
            }
            return;
        }

        for (var f = 0; f < forbidden.Length; f++)
        {
            ref readonly var spec = ref forbidden[f];
            if (spec.EntityId != 0UL)
            {
                _nextExcludedTargets.Add(spec.EntityId);
                _nextDamageExcludedTargets.Add(spec.EntityId);
            }
            else if (spec.DataId != 0u)
            {
                for (var i = 0; i < entities.Length; i++)
                {
                    ref readonly var entity = ref entities[i];
                    if (entity.DataId == spec.DataId)
                    {
                        _nextExcludedTargets.Add(entity.ObjectId);
                        _nextDamageExcludedTargets.Add(entity.ObjectId);
                    }
                }
            }
        }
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
            // 当前目标实体已从快照消失（死亡离场/脱战消隐），允许立即切火。
            return (true, true, false);
        }

        var isCombatEntity = currentEntity.Category == CombatEntityCategory.Hostile
            || currentEntity.IsHostile == true
            || _automaticTarget?.ObjectId == currentId
            || _ranker.IsMechanicTargetEntity(frame, currentEntity);
        if (!isCombatEntity)
            return (false, false, false);

        var invalid = currentEntity.IsDead != false
            || currentEntity.CurrentHp == 0
            || currentEntity.CurrentHp == 1
            || currentEntity.IsTargetable != true
            || _excludedTargets.Contains(currentId)
            || _blockedTargets.Contains(currentId)
            || !_ranker.IsAllowedByDuty(frame, currentId);
        if (invalid)
            return (true, true, false);

        var parryBlocked = IsBlockedByDirectionalParry(in frame, in currentEntity, directionalParries);
        return (true, false, parryBlocked);
    }

    private bool RefreshParriedTargets(in CombatFrame frame, ReadOnlySpan<CombatHintSpec> directionalParries)
    {
        _nextParriedTargets.Clear();
        if (!directionalParries.IsEmpty && frame.Player.PositionYalms is { } playerPos && Geometry.IsFinite(playerPos))
        {
            var entities = frame.Entities.Span;
            for (var p = 0; p < directionalParries.Length; p++)
            {
                ref readonly var parry = ref directionalParries[p];
                if (parry.Kind != CombatHintKind.DirectionalParry || parry.SourceEntityId == 0UL)
                    continue;

                if (TargetSelection.TryFindEntity(frame, parry.SourceEntityId, out var enemy)
                    && IsPlayerInsideDirectionalParryArc(in enemy, playerPos, in parry))
                {
                    _nextParriedTargets.Add(parry.SourceEntityId);
                }
            }
        }

        if (_parriedTargets.SetEquals(_nextParriedTargets))
            return false;

        (_parriedTargets, _nextParriedTargets) = (_nextParriedTargets, _parriedTargets);
        return true;
    }

    private static bool IsBlockedByDirectionalParry(
        in CombatFrame frame,
        in EntitySnapshot enemy,
        ReadOnlySpan<CombatHintSpec> directionalParries)
    {
        if (directionalParries.IsEmpty || frame.Player.PositionYalms is not { } playerPos || !Geometry.IsFinite(playerPos))
            return false;

        for (var i = 0; i < directionalParries.Length; i++)
        {
            ref readonly var parry = ref directionalParries[i];
            if (parry.Kind != CombatHintKind.DirectionalParry || parry.SourceEntityId != enemy.ObjectId)
                continue;

            if (IsPlayerInsideDirectionalParryArc(in enemy, playerPos, in parry))
                return true;
        }

        return false;
    }

    private void ClearManualHoldPrioritySnapshot()
    {
        _manualHoldKnownPriorityTargetCount = 0;
        _hasManualHoldPrioritySnapshot = false;
        _manualHoldKnownTimelineFocusCount = 0;
        _hasManualHoldTimelineFocusSnapshot = false;
    }

    private void CaptureManualHoldTimelineFocusSnapshot(IReadOnlyList<TimelineTarget>? timelineTargets, long? combatElapsedMs)
    {
        _manualHoldKnownTimelineFocusCount = 0;
        _hasManualHoldTimelineFocusSnapshot = true;
        if (timelineTargets is null || timelineTargets.Count == 0)
            return;
        for (var i = 0; i < timelineTargets.Count && _manualHoldKnownTimelineFocusCount < _manualHoldKnownTimelineFocusKeys.Length; i++)
        {
            var t = timelineTargets[i];
            if (t.Role != TimelineTargetRole.Focus || !EnemyTargetRanker.IsTimelineTargetActiveForSelector(t, combatElapsedMs))
                continue;
            _manualHoldKnownTimelineFocusKeys[_manualHoldKnownTimelineFocusCount++] = ComputeTimelineFocusKey(t);
        }
    }

    private bool HasNewTimelineFocusSinceManual(IReadOnlyList<TimelineTarget>? timelineTargets, long? combatElapsedMs)
    {
        if (!_hasManualHoldTimelineFocusSnapshot || timelineTargets is null || timelineTargets.Count == 0)
            return false;
        for (var i = 0; i < timelineTargets.Count; i++)
        {
            var t = timelineTargets[i];
            if (t.Role != TimelineTargetRole.Focus || !EnemyTargetRanker.IsTimelineTargetActiveForSelector(t, combatElapsedMs))
                continue;
            var key = ComputeTimelineFocusKey(t);
            var known = false;
            for (var k = 0; k < _manualHoldKnownTimelineFocusCount; k++)
            {
                if (_manualHoldKnownTimelineFocusKeys[k] == key)
                {
                    known = true;
                    break;
                }
            }
            if (!known)
                return true;
        }
        return false;
    }

    private static ulong ComputeTimelineFocusKey(TimelineTarget target) =>
        ((ulong)target.DataId << 32) ^ (uint)target.SpawnMs ^ ((ulong)(target.BnpcNameId ?? 0u) << 16);

    private void CaptureManualHoldPrioritySnapshot(ReadOnlySpan<PriorityTargetSpec> prioritySpecs)
    {
        _manualHoldKnownPriorityTargetCount = 0;
        _hasManualHoldPrioritySnapshot = true;
        for (var i = 0; i < prioritySpecs.Length && _manualHoldKnownPriorityTargetCount < _manualHoldKnownPriorityTargets.Length; i++)
        {
            ref readonly var spec = ref prioritySpecs[i];
            if (spec.Kind == PriorityTargetKind.Forbidden || spec.Priority <= 0)
                continue;
            _manualHoldKnownPriorityTargets[_manualHoldKnownPriorityTargetCount++] = new PriorityTargetIdentity(spec.EntityId, spec.DataId);
        }
    }

    private bool HasNewPriorityTargetSinceManual(ReadOnlySpan<PriorityTargetSpec> prioritySpecs)
    {
        if (!_hasManualHoldPrioritySnapshot || prioritySpecs.IsEmpty)
            return false;

        for (var i = 0; i < prioritySpecs.Length; i++)
        {
            ref readonly var spec = ref prioritySpecs[i];
            if (spec.Kind == PriorityTargetKind.Forbidden || spec.Priority <= 0)
                continue;

            var known = false;
            for (var k = 0; k < _manualHoldKnownPriorityTargetCount; k++)
            {
                if (_manualHoldKnownPriorityTargets[k].Matches(in spec))
                {
                    known = true;
                    break;
                }
            }

            if (!known)
                return true;
        }

        return false;
    }

    private readonly struct PriorityTargetIdentity(ulong entityId, uint dataId)
    {
        private readonly ulong _entityId = entityId;
        private readonly uint _dataId = dataId;

        public bool Matches(in PriorityTargetSpec spec) =>
            spec.EntityId != 0UL
                ? _entityId == spec.EntityId
                : _entityId == 0UL && _dataId == spec.DataId;
    }

    private static bool IsPartyMember(in CombatFrame frame, ulong objectId)
    {
        foreach (ref readonly var member in frame.Party.Span)
        {
            if (member.ObjectId == objectId)
                return true;
        }
        return false;
    }

    private static bool IsPlayerInsideDirectionalParryArc(
        in EntitySnapshot enemy,
        System.Numerics.Vector3 playerPos,
        in CombatHintSpec parry)
    {
        if (enemy.PositionYalms is not { } enemyPos || !Geometry.IsFinite(enemyPos))
            return false;

        var shieldDir = float.IsFinite(parry.DirectionRad)
            ? parry.DirectionRad
            : (enemy.FacingRadians ?? float.NaN);
        if (!float.IsFinite(shieldDir))
            return false;

        var halfAngle = float.IsFinite(parry.ArcHalfAngleRad) && parry.ArcHalfAngleRad > 0f
            ? parry.ArcHalfAngleRad
            : DefaultDirectionalParryHalfAngleRad;

        if (!Geometry.TryBearing(enemyPos, playerPos, out var bearing)
            || !Geometry.TryShortestTurn(shieldDir, bearing, out var offset))
        {
            return false;
        }

        return MathF.Abs(offset) <= halfAngle;
    }

    private bool RefreshBlockedTargets(in CombatFrame frame, long now)
    {
        foreach (ref readonly var entry in frame.BlockedTargets.Span)
            if (entry.ExpiresAtMs > now)
                _nextBlockedTargets.Add(entry.ObjectId);

        if (_blockedTargets.SetEquals(_nextBlockedTargets))
            return false;

        (_blockedTargets, _nextBlockedTargets) = (_nextBlockedTargets, _blockedTargets);
        return true;
    }
}
