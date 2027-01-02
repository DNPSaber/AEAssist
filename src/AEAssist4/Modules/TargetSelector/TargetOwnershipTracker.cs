using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Mechanics;

namespace AEAssist4.TargetSelector;

/// <summary>
/// 选敌所有权与手动保护追踪器：统一管理自动目标、友方硬目标下的虚拟敌对目标、
/// 程序化切换回写宽限窗与手动选敌瞬间的优先/时间轴快照。
/// </summary>
internal sealed class TargetOwnershipTracker
{
    private const long ManualSelectionHoldMs = 1_200;
    private const long ProgrammaticSwitchGraceMs = 100;
    private const float SelectionRangeYalms = 30f;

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
    private long _preserveCurrentUntilMs;
    private readonly PriorityTargetIdentity[] _manualHoldKnownPriorityTargets = new PriorityTargetIdentity[EncounterMechanicSink.MaxPriorityTargets];
    private int _manualHoldKnownPriorityTargetCount;
    private bool _hasManualHoldPrioritySnapshot;
    private readonly ulong[] _manualHoldKnownTimelineFocusKeys = new ulong[16];
    private int _manualHoldKnownTimelineFocusCount;
    private bool _hasManualHoldTimelineFocusSnapshot;

    /// <summary>当前由选择器自动持有的硬目标。</summary>
    public (ulong ObjectId, uint DataId)? AutomaticTarget => _automaticTarget;

    /// <summary>当前友方硬目标下的虚拟敌对目标。</summary>
    public (ulong ObjectId, uint DataId)? VirtualAttackTarget => _virtualAttackTarget;

    /// <summary>上一帧返回结果是否为虚拟敌对目标。</summary>
    public bool LastSelectionIsVirtualTarget => _lastSelectionIsVirtualTarget;

    /// <summary>当前手动保护截止时间戳（毫秒）。</summary>
    public long PreserveCurrentUntilMs => _preserveCurrentUntilMs;

    /// <summary>当前被记录为手动点选的目标 ID。</summary>
    public ulong ManualSelectedTargetId => _manualSelectedTargetId;

    /// <summary>每帧开始重置当帧虚拟目标标记。</summary>
    public void BeginFrame() => _lastSelectionIsVirtualTarget = false;

    /// <summary>重置全部跨帧所有权状态。</summary>
    public void ResetAll()
    {
        _scope = null;
        _lastHardEnemy = null;
        _carriedEnemy = false;
        _manualSelectedTargetId = 0UL;
        _programmaticPreviousTarget = null;
        _programmaticSwitchUntilMs = 0;
        _automaticTarget = null;
        _virtualAttackTarget = null;
        _lastSelectionIsVirtualTarget = false;
        ClearManualHoldSnapshots();
    }

    /// <summary>在动作压制或选敌跳帧时清除虚拟目标与最近硬敌记录。</summary>
    public void ClearTransientEnemy()
    {
        _virtualAttackTarget = null;
        _lastHardEnemy = null;
    }

    /// <summary>清除最近硬敌记录（选择被跳过时调用）。</summary>
    public void ClearLastHardEnemy() => _lastHardEnemy = null;

    /// <summary>清除自动目标记录。</summary>
    public void ClearAutomaticTarget() => _automaticTarget = null;

    /// <summary>清除虚拟目标记录并复位标志。</summary>
    public void ClearVirtualTarget()
    {
        _virtualAttackTarget = null;
        _lastSelectionIsVirtualTarget = false;
    }

    /// <summary>在目标失效或切换为自动目标后清除手动锁定 ID。</summary>
    public void ClearManualSelectedIfStale(ulong currentId, bool currentAliveAndEligible)
    {
        if (_manualSelectedTargetId != 0UL && (_manualSelectedTargetId != currentId || !currentAliveAndEligible))
            _manualSelectedTargetId = 0UL;
    }

    /// <summary>若进入新场景/会话/角色则返回 true，并复位范围相关状态。</summary>
    public bool SyncScope((uint TerritoryId, ulong RuntimeSessionId, ulong PlayerId) scope, ulong? current, long now, out bool hadPreviousScope)
    {
        if (_scope == scope)
        {
            hadPreviousScope = true;
            return false;
        }

        hadPreviousScope = _scope is not null;
        _scope = scope;
        _observedTarget = current;
        _lastHardEnemy = null;
        _carriedEnemy = false;
        _manualSelectedTargetId = 0UL;
        _programmaticPreviousTarget = null;
        _programmaticSwitchUntilMs = 0;
        _automaticTarget = null;
        _virtualAttackTarget = null;
        _preserveCurrentUntilMs = now;
        ClearManualHoldSnapshots();
        return true;
    }

    /// <summary>记录程序化切换目标，开启客户端回写滞后宽限期。</summary>
    public void RecordProgrammaticSwitch(ulong? previousTarget, ulong? nextTarget, long now)
    {
        _programmaticPreviousTarget = previousTarget;
        _observedTarget = nextTarget;
        _manualSelectedTargetId = 0UL;
        _programmaticSwitchUntilMs = now + ProgrammaticSwitchGraceMs;
    }

    /// <summary>记录选择器自动提交的硬目标并解除手动保护。</summary>
    public void CommitAutomaticTarget(ulong objectId, uint dataId, ulong? previousTarget, long now)
    {
        RecordProgrammaticSwitch(previousTarget, objectId, now);
        _automaticTarget = (objectId, dataId);
        _preserveCurrentUntilMs = now;
        ClearManualHoldSnapshots();
    }

    /// <summary>记录选择器提交的虚拟敌对目标并解除手动保护。</summary>
    public void CommitVirtualTarget(ulong objectId, uint dataId, long now)
    {
        _carriedEnemy = false;
        _virtualAttackTarget = (objectId, dataId);
        _preserveCurrentUntilMs = now;
        ClearManualHoldSnapshots();
        _lastSelectionIsVirtualTarget = true;
    }

    /// <summary>更新真实硬目标观测、手动选敌快照与友方目标下的虚拟敌对目标。</summary>
    public bool UpdateOwnershipAndVirtualTarget(
        in CombatFrame frame,
        TargetSelectorSettings settings,
        EnemyTargetRanker ranker,
        TargetExclusionState exclusions,
        bool scriptedTargetsOnly,
        bool inCombat,
        ulong? realCurrent,
        long now,
        ReadOnlySpan<PriorityTargetSpec> prioritySpecs,
        IReadOnlyList<TimelineTarget>? timelineTargets,
        Func<ulong, uint, bool> canAttackUnflaggedBattleNpc,
        out bool resetEvaluationThrottle,
        out ulong? effectiveCurrent)
    {
        resetEvaluationThrottle = false;
        var previousEnemy = _lastHardEnemy;
        _lastHardEnemy = scriptedTargetsOnly && inCombat && settings.AttackEnemiesWhileTargetingAlly
            && realCurrent is > 0 and var actualId
            && TargetSelection.TryFindEntity(in frame, actualId, out var actual)
            && actual.IsHostile == true && actual.Category == CombatEntityCategory.Hostile
            ? (actual.ObjectId, actual.DataId) : null;

        var useVirtualTarget = settings.Enabled
            && settings.AttackEnemiesWhileTargetingAlly
            && realCurrent is > 0
            && IsAllyHardTarget(in frame, realCurrent.Value, ranker, canAttackUnflaggedBattleNpc);

        if (useVirtualTarget)
        {
            var prior = scriptedTargetsOnly ? previousEnemy?.ObjectId : _observedTarget;
            if (_virtualAttackTarget is null
                && prior is > 0 and var prevHardId
                && !IsAllyHardTarget(in frame, prevHardId, ranker, canAttackUnflaggedBattleNpc)
                && TargetSelection.TryFindEntity(frame, prevHardId, out var prevEntity)
                && (!scriptedTargetsOnly || previousEnemy?.DataId == prevEntity.DataId)
                && IsEligibleTarget(in frame, in prevEntity, exclusions, ranker)
                && ((prevEntity.Category == CombatEntityCategory.Hostile && prevEntity.IsHostile == true)
                    || ranker.IsMechanicTargetEntity(in frame, in prevEntity))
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
            ClearManualHoldSnapshots();

            if (_virtualAttackTarget is { } activeVirtual
                && !IsVirtualTargetRetainable(in frame, activeVirtual, exclusions, ranker))
            {
                _virtualAttackTarget = null;
                resetEvaluationThrottle = true;
            }
        }
        else
        {
            _carriedEnemy = false;
            _virtualAttackTarget = null;
            if (realCurrent != _observedTarget)
            {
                if (!IsWithinProgrammaticSwitchGrace(in frame, realCurrent, now))
                {
                    _observedTarget = realCurrent;
                    _manualSelectedTargetId = realCurrent is > 0 ? realCurrent.Value : 0UL;
                    _programmaticPreviousTarget = null;
                    _programmaticSwitchUntilMs = 0;
                    _automaticTarget = null;
                    _preserveCurrentUntilMs = realCurrent is > 0 ? now + ManualSelectionHoldMs : now;
                    if (realCurrent is > 0)
                    {
                        CaptureManualHoldPrioritySnapshot(prioritySpecs);
                        CaptureManualHoldTimelineFocusSnapshot(timelineTargets, frame.Encounter.CombatElapsedMs);
                    }
                    else
                    {
                        ClearManualHoldSnapshots();
                    }
                    resetEvaluationThrottle = true;
                }
            }
            else if (_programmaticSwitchUntilMs != 0)
            {
                _programmaticPreviousTarget = null;
                _programmaticSwitchUntilMs = 0;
            }
        }

        effectiveCurrent = useVirtualTarget ? _virtualAttackTarget?.ObjectId : realCurrent;
        return useVirtualTarget;
    }

    /// <summary>尝试保留并返回当前虚拟目标。</summary>
    public bool TryReturnVirtualTarget(
        in CombatFrame evalFrame,
        TargetExclusionState exclusions,
        EnemyTargetRanker ranker,
        out ulong selectedObjectId)
    {
        if (_virtualAttackTarget is { } active && IsVirtualTargetRetainable(in evalFrame, active, exclusions, ranker))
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

    /// <summary>判断在手动锁定瞬间之后是否新刷入了优先级大于 0 的机制目标。</summary>
    public bool HasNewPriorityTargetSinceManual(ReadOnlySpan<PriorityTargetSpec> prioritySpecs)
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

    /// <summary>判断在手动锁定瞬间之后是否出现了新的时间轴 focus 目标。</summary>
    public bool HasNewTimelineFocusSinceManual(IReadOnlyList<TimelineTarget>? timelineTargets, long? combatElapsedMs)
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

    private void ClearManualHoldSnapshots()
    {
        _manualHoldKnownPriorityTargetCount = 0;
        _hasManualHoldPrioritySnapshot = false;
        _manualHoldKnownTimelineFocusCount = 0;
        _hasManualHoldTimelineFocusSnapshot = false;
    }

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

    private bool IsWithinProgrammaticSwitchGrace(in CombatFrame frame, ulong? current, long now)
    {
        if (_programmaticSwitchUntilMs == 0 || now > _programmaticSwitchUntilMs || current != _programmaticPreviousTarget)
            return false;
        if (current is > 0)
            return true;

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

    private bool IsVirtualTargetRetainable(
        in CombatFrame frame,
        (ulong ObjectId, uint DataId) virtualTarget,
        TargetExclusionState exclusions,
        EnemyTargetRanker ranker)
    {
        if (!TargetSelection.TryFindEntity(frame, virtualTarget.ObjectId, out var entity))
            return false;
        if (entity.DataId != virtualTarget.DataId)
            return false;
        if (!IsEligibleTarget(in frame, in entity, exclusions, ranker)
            || exclusions.ParriedTargets.Contains(entity.ObjectId)
            || !IsWithinRange(in frame, in entity, SelectionRangeYalms))
            return false;
        if (!_carriedEnemy)
            return true;

        return (frame.Encounter.InCombat ?? frame.Player.InCombat) == true
            && entity is { Category: CombatEntityCategory.Hostile, IsHostile: true }
            && (frame.EnemyList.IsAvailable ? frame.EnemyList.Contains(entity.ObjectId) : entity.InCombat == true);
    }

    private static bool IsAllyHardTarget(
        in CombatFrame frame,
        ulong objectId,
        EnemyTargetRanker ranker,
        Func<ulong, uint, bool> canAttackUnflaggedBattleNpc)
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
        if (ranker.IsMechanicTargetEntity(in frame, in entity))
            return false;
        if (entity.IsPlayerCharacter != true
            && entity.BattleNpcNameId is not null
            && entity.IsDead == false && entity.CurrentHp is > 1 && entity.IsTargetable == true
            && canAttackUnflaggedBattleNpc(objectId, entity.DataId))
            return false;
        return true;
    }

    private static bool IsEligibleTarget(
        in CombatFrame frame,
        in EntitySnapshot entity,
        TargetExclusionState exclusions,
        EnemyTargetRanker ranker)
    {
        if (entity.ObjectId == 0 || entity.ObjectId == frame.Player.ObjectId)
            return false;
        if (entity.IsDead != false || entity.CurrentHp == 0 || entity.CurrentHp == 1 || entity.IsTargetable != true)
            return false;
        return !exclusions.ExcludedTargets.Contains(entity.ObjectId)
            && !exclusions.BlockedTargets.Contains(entity.ObjectId)
            && ranker.IsAllowedByDuty(frame, entity.ObjectId);
    }

    private static bool IsWithinRange(in CombatFrame frame, in EntitySnapshot entity, float maxRangeYalms)
    {
        if (maxRangeYalms <= 0f)
            return true;
        return FrameQuery.HitboxDistanceYalms(frame.Player, entity) is { } distance
            && float.IsFinite(distance) && distance <= maxRangeYalms;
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

    private static ulong ComputeTimelineFocusKey(TimelineTarget target) =>
        ((ulong)target.DataId << 32) ^ (uint)target.SpawnMs ^ ((ulong)(target.BnpcNameId ?? 0u) << 16);

    private readonly struct PriorityTargetIdentity(ulong entityId, uint dataId)
    {
        private readonly ulong _entityId = entityId;
        private readonly uint _dataId = dataId;

        public bool Matches(in PriorityTargetSpec spec) =>
            spec.EntityId != 0UL
                ? _entityId == spec.EntityId
                : _entityId == 0UL && _dataId == spec.DataId;
    }
}
