using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.MemApi;
using AEAssist4.Simulation;

namespace AEAssist4.Simulator.Mocks;

/// <summary>模拟副本特殊动作提交记录。</summary>
public readonly record struct DutyActionUseRecord(long SubmittedAtMs, uint ActionId, ResolvedActionTarget Target);

/// <summary>
/// <see cref="IMemApiAction"/> 的离线模拟包装器：默认将全部职业技能与道具请求透传给
/// <see cref="SimulatedCombatWorld"/>，并额外提供独立的副本特殊动作（Duty Action）槽位配置、
/// 冷却/充能推进及可选 RTT 延迟生效模拟（用于防连按/双切测试）。
/// </summary>
public sealed class MockMemApiAction(SimulatedCombatWorld world) : IMemApiAction
{
    /// <summary>副本特殊动作最大槽位数（对齐客户端 <c>DutyActionManager</c> 的 5 个槽位）。</summary>
    public const int DutyActionSlotCount = 5;

    private struct DutySlotEntry
    {
        public bool Configured;
        public DutyActionSlotSnapshot Snapshot;
        public float RecastDurationMs;
        public long CooldownExpiresAtMs;
        public Action<SimulatedCombatWorld, uint, ResolvedActionTarget>? OnEffectApplied;
    }

    private readonly record struct PendingDutyActionEffect(
        long DueAtMs,
        int SlotIndex,
        uint ActionId,
        ResolvedActionTarget Target);

    private readonly IMemApiAction _inner = world;
    private readonly DutySlotEntry[] _dutySlots = new DutySlotEntry[DutyActionSlotCount];
    private readonly List<PendingDutyActionEffect> _pendingEffects = [];
    private readonly List<DutyActionUseRecord> _dutyActionUseHistory = [];
    private int _validSlotCount;
    private ushort _dutySequenceDelta;
    private bool _pendingSequenceAdvance;
    private uint _lastDutyActionId;

    /// <summary>模拟副本动作提交后到冷却/充能/效果落地的网络往返延迟（毫秒）；默认 0 表示立即生效。</summary>
    public long SimulatedActionEffectDelayMs { get; set; }

    /// <summary>尚未到达落地时刻的在途副本动作效果数量。</summary>
    public int PendingEffectCount
    {
        get
        {
            FlushDueEffects();
            return _pendingEffects.Count;
        }
    }

    /// <summary>通过副本特殊动作路径成功提交的历史记录。</summary>
    public IReadOnlyList<DutyActionUseRecord> DutyActionUseHistory => _dutyActionUseHistory;

    /// <summary>配置单个副本特殊动作槽位（槽位 0..4 相互独立，0 号槽未激活不会遮蔽后续槽位）。</summary>
    public void SetDutyActionSlot(
        int slotIndex,
        DutyActionSlotSnapshot snapshot,
        float recastDurationMs = 0f,
        Action<SimulatedCombatWorld, uint, ResolvedActionTarget>? onEffectApplied = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(slotIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(slotIndex, DutyActionSlotCount);

        var normalizedRecast = float.IsFinite(recastDurationMs) && recastDurationMs > 0f ? recastDurationMs : 0f;
        var initialCooldownMs = float.IsFinite(snapshot.CooldownRemainingMs) && snapshot.CooldownRemainingMs > 0f
            ? snapshot.CooldownRemainingMs
            : 0f;

        _dutySlots[slotIndex] = new DutySlotEntry
        {
            Configured = true,
            Snapshot = snapshot with { CooldownRemainingMs = initialCooldownMs },
            RecastDurationMs = normalizedRecast,
            CooldownExpiresAtMs = initialCooldownMs > 0f
                ? world.MonotonicTimeMs + (long)MathF.Ceiling(initialCooldownMs)
                : world.MonotonicTimeMs,
            OnEffectApplied = onEffectApplied
        };

        if (slotIndex + 1 > _validSlotCount)
            _validSlotCount = slotIndex + 1;
    }

    /// <summary>批量替换当前副本特殊动作槽位表（最多 5 槽）。</summary>
    public void SetDutyActions(ReadOnlySpan<DutyActionSlotSnapshot> slots)
    {
        ClearDutyActions();
        var count = Math.Min(slots.Length, DutyActionSlotCount);
        for (var index = 0; index < count; index++)
            SetDutyActionSlot(index, slots[index]);
    }

    /// <summary>清空全部副本特殊动作槽位、待落地延迟效果与提交记录。</summary>
    public void ClearDutyActions()
    {
        Array.Clear(_dutySlots);
        _pendingEffects.Clear();
        _dutyActionUseHistory.Clear();
        _validSlotCount = 0;
        _pendingSequenceAdvance = false;
        _lastDutyActionId = 0;
    }

    /// <summary>结算所有已到达或超过 <see cref="SimulatedCombatWorld.MonotonicTimeMs"/> 的在途延迟副本动作效果。</summary>
    public void FlushDueEffects()
    {
        if (_pendingEffects.Count == 0)
            return;

        var nowMs = world.MonotonicTimeMs;
        for (var index = 0; index < _pendingEffects.Count;)
        {
            var pending = _pendingEffects[index];
            if (pending.DueAtMs > nowMs)
            {
                index++;
                continue;
            }

            _pendingEffects.RemoveAt(index);
            ApplyDutyActionEffect(pending.SlotIndex, pending.ActionId, pending.Target, pending.DueAtMs);
        }
    }

    public void ScheduleOwnedStatusRemoval(uint statusId, long delayMs) =>
        world.ScheduleOwnedStatusRemoval(statusId, delayMs);

    public float AnimationLock => world.AnimationLock;
    public uint? SkillSpeed => world.SkillSpeed;
    public uint? SpellSpeed => world.SpellSpeed;
    public uint? CriticalHit => world.CriticalHit;
    public uint? DirectHit => world.DirectHit;
    public uint? Determination => world.Determination;

    public int ReadDutyActions(Span<DutyActionSlotSnapshot> destination)
    {
        FlushDueEffects();
        if (destination.IsEmpty || world.IsSourceLost || _validSlotCount == 0)
            return 0;

        var count = Math.Min(destination.Length, _validSlotCount);
        var nowMs = world.MonotonicTimeMs;
        for (var index = 0; index < count; index++)
        {
            ref readonly var entry = ref _dutySlots[index];
            if (!entry.Configured)
            {
                destination[index] = default;
                continue;
            }

            destination[index] = entry.Snapshot with
            {
                CooldownRemainingMs = ComputeLiveCooldownMs(in entry, nowMs)
            };
        }

        return count;
    }

    public PhantomActionSlots ReadPhantomActions()
    {
        FlushDueEffects();
        if (_validSlotCount == 0 || !_dutySlots[0].Configured || !_dutySlots[0].Snapshot.IsActive)
            return _inner.ReadPhantomActions();

        PhantomActionSlots slots = default;
        var count = Math.Min(PhantomActionSlots.Count, _validSlotCount);
        for (var index = 0; index < count; index++)
        {
            if (_dutySlots[index].Configured)
                slots[index] = _dutySlots[index].Snapshot.ActionId;
        }

        return slots;
    }

    public bool IsUnlocked(uint spellId)
    {
        FlushDueEffects();
        if (TryFindDutySlot(spellId, out var slotIndex))
            return _dutySlots[slotIndex].Snapshot.IsActive;
        return world.IsUnlocked(spellId);
    }

    public bool IsReady(uint spellId)
    {
        FlushDueEffects();
        if (TryFindDutySlot(spellId, out var slotIndex))
        {
            ref readonly var entry = ref _dutySlots[slotIndex];
            return !world.IsSourceLost
                && entry.Snapshot.IsActive
                && world.AnimationLock <= 0f
                && world.CurrentCastingActionId() == 0
                && ComputeLiveCooldownMs(in entry, world.MonotonicTimeMs) <= 0f
                && (entry.Snapshot.MaxCharges == 0 || entry.Snapshot.CurrentCharges > 0);
        }

        return world.IsReady(spellId);
    }

    public bool AreUseConditionsMet(uint spellId, bool targetSelf = false)
    {
        FlushDueEffects();
        if (TryFindDutySlot(spellId, out var slotIndex))
        {
            ref readonly var entry = ref _dutySlots[slotIndex];
            return !world.IsSourceLost
                && entry.Snapshot.IsActive
                && (entry.Snapshot.MaxCharges == 0 || entry.Snapshot.CurrentCharges > 0);
        }

        return world.AreUseConditionsMet(spellId, targetSelf);
    }

    public bool IsReadyOnTarget(uint spellId, ulong targetObjectId)
    {
        FlushDueEffects();
        if (TryFindDutySlot(spellId, out _))
        {
            if (!IsReady(spellId))
                return false;
            return CheckActionRange(spellId, ResolvedActionTarget.ForObjectId(targetObjectId)) == ActionRangeCheck.Ok;
        }
        return _inner.IsReadyOnTarget(spellId, targetObjectId);
    }

    public bool CanQueueGcd(uint spellId, float cooldownRemainingMs, ulong targetObjectId = 0xE000_0000) =>
        world.CanQueueGcd(spellId, cooldownRemainingMs, targetObjectId);

    public bool CanQueueGcd(uint spellId, float cooldownRemainingMs, ulong targetObjectId, bool ignoreActionQueued) =>
        world.CanQueueGcd(spellId, cooldownRemainingMs, targetObjectId, ignoreActionQueued);

    public bool IsLevelEnough(uint spellId)
    {
        FlushDueEffects();
        if (TryFindDutySlot(spellId, out var slotIndex))
            return _dutySlots[slotIndex].Snapshot.IsActive;
        return world.IsLevelEnough(spellId);
    }

    public bool IsActionOffCooldown(uint spellId)
    {
        FlushDueEffects();
        if (TryFindDutySlot(spellId, out var slotIndex))
        {
            ref readonly var entry = ref _dutySlots[slotIndex];
            return entry.Snapshot.IsActive
                && ComputeLiveCooldownMs(in entry, world.MonotonicTimeMs) <= 0f;
        }

        return world.IsActionOffCooldown(spellId);
    }

    public bool IsResourceSufficient(uint spellId)
    {
        FlushDueEffects();
        if (TryFindDutySlot(spellId, out var slotIndex))
        {
            ref readonly var entry = ref _dutySlots[slotIndex];
            return entry.Snapshot.IsActive
                && (entry.Snapshot.MaxCharges == 0 || entry.Snapshot.CurrentCharges > 0);
        }

        return world.IsResourceSufficient(spellId);
    }

    public float GetGCDDurationMs() => world.GetGCDDurationMs();
    public float GetRemainingGCDMs() => world.GetRemainingGCDMs();
    public ComboSnapshot? ReadCombo() => world.ReadCombo();

    public float GetCooldownMs(uint spellId)
    {
        FlushDueEffects();
        if (TryFindDutySlot(spellId, out var slotIndex))
            return ComputeLiveCooldownMs(in _dutySlots[slotIndex], world.MonotonicTimeMs);
        return world.GetCooldownMs(spellId);
    }

    public float GetNextChargeMs(uint spellId)
    {
        FlushDueEffects();
        if (TryFindDutySlot(spellId, out var slotIndex))
        {
            ref readonly var entry = ref _dutySlots[slotIndex];
            if (entry.Snapshot.MaxCharges <= 1 || entry.Snapshot.CurrentCharges >= entry.Snapshot.MaxCharges)
                return 0f;
            return ComputeLiveCooldownMs(in entry, world.MonotonicTimeMs);
        }

        return world.GetNextChargeMs(spellId);
    }

    public TimeSpan GetRecastTime(uint spellId)
    {
        FlushDueEffects();
        if (TryFindDutySlot(spellId, out var slotIndex))
            return TimeSpan.FromMilliseconds(_dutySlots[slotIndex].RecastDurationMs);
        return world.GetRecastTime(spellId);
    }

    public uint CurrentCharges(uint spellId)
    {
        FlushDueEffects();
        if (TryFindDutySlot(spellId, out var slotIndex))
            return _dutySlots[slotIndex].Snapshot.CurrentCharges;
        return world.CurrentCharges(spellId);
    }

    public int MaxCharges(uint spellId)
    {
        FlushDueEffects();
        if (TryFindDutySlot(spellId, out var slotIndex))
            return _dutySlots[slotIndex].Snapshot.MaxCharges;
        return world.MaxCharges(spellId);
    }

    public uint CheckActionChange(uint spellId)
    {
        FlushDueEffects();
        if (TryFindDutySlot(spellId, out var slotIndex))
        {
            var adjusted = _dutySlots[slotIndex].Snapshot.AdjustedActionId;
            return adjusted != 0 ? adjusted : spellId;
        }

        return world.CheckActionChange(spellId);
    }

    public ActionRangeCheck CheckActionRange(uint spellId, ResolvedActionTarget frozenTarget)
    {
        FlushDueEffects();
        if (TryFindDutySlot(spellId, out var slotIndex))
        {
            ref readonly var slot = ref _dutySlots[slotIndex].Snapshot;
            if (slot.IsTargetArea || frozenTarget.Kind == ResolvedActionTargetKind.Location || slot.RangeYalms <= 0f)
                return ActionRangeCheck.Ok;

            if (frozenTarget.ObjectId == world.Player.ObjectId)
                return ActionRangeCheck.Ok;

            if (!world.TryGetEntity(frozenTarget.ObjectId, out var entity) || entity.Snapshot.PositionYalms is not { } pos)
                return ActionRangeCheck.TargetUnresolved;

            var dx = world.Player.PositionYalms.X - pos.X;
            var dz = world.Player.PositionYalms.Z - pos.Z;
            var centerDist = MathF.Sqrt((dx * dx) + (dz * dz));
            var hitboxDist = MathF.Max(0f, centerDist - (world.Player.HitboxRadiusYalms + (entity.Snapshot.HitboxRadiusYalms ?? 0f)));
            return hitboxDist <= slot.RangeYalms ? ActionRangeCheck.Ok : ActionRangeCheck.OutOfRange;
        }

        return world.CheckActionRange(spellId, frozenTarget);
    }

    public float GetActionRange(uint spellId)
    {
        FlushDueEffects();
        if (TryFindDutySlot(spellId, out var slotIndex))
            return _dutySlots[slotIndex].Snapshot.RangeYalms;
        return world.GetActionRange(spellId);
    }

    public ushort? RecastGroup(uint spellId)
    {
        FlushDueEffects();
        if (TryFindDutySlot(spellId, out _))
            return null;
        return world.RecastGroup(spellId);
    }

    public bool? IsGcdAction(uint spellId)
    {
        FlushDueEffects();
        if (TryFindDutySlot(spellId, out var slotIndex))
            return _dutySlots[slotIndex].Snapshot.IsGcd;
        return world.IsGcdAction(spellId);
    }
    public uint CurrentCastingActionId() => world.CurrentCastingActionId();
    public BattleCastRead? ReadCurrentCast() => world.ReadCurrentCast();
    public void SuppressCombatActions(ulong expectedPlayerId) => world.SuppressCombatActions(expectedPlayerId);
    public void SuppressPendingCombatActions(ulong expectedPlayerId) => world.SuppressPendingCombatActions(expectedPlayerId);
    public void SuppressAutoAttack(ulong expectedPlayerId) => _inner.SuppressAutoAttack(expectedPlayerId);
    public bool TryCancelCast(ulong expectedPlayerId) => world.TryCancelCast(expectedPlayerId);

    public long GetCastTimeMs(uint spellId)
    {
        FlushDueEffects();
        if (TryFindDutySlot(spellId, out var slotIndex))
            return (long)MathF.Max(0f, _dutySlots[slotIndex].Snapshot.CastTimeMs);
        return world.GetCastTimeMs(spellId);
    }

    public ItemStateRead ReadItemState(uint itemId) => world.ReadItemState(itemId);
    public uint ResolveUsableItemId(uint itemId) => _inner.ResolveUsableItemId(itemId);

    public ActionSequenceRead ReadActionSequence()
    {
        FlushDueEffects();
        var inner = world.ReadActionSequence();
        if (!inner.Available)
            return inner;

        var combinedSequence = unchecked((ushort)(inner.Sequence + _dutySequenceDelta));
        if (_pendingSequenceAdvance)
        {
            _pendingSequenceAdvance = false;
            var actionId = _lastDutyActionId;
            _lastDutyActionId = 0;
            return new ActionSequenceRead(true, true, combinedSequence, actionId);
        }

        return inner with { Sequence = combinedSequence };
    }

    public ActionQueueRead? ReadActionQueue()
    {
        FlushDueEffects();
        var inner = world.ReadActionQueue();
        if (inner is not { } queue)
            return null;

        return queue with { Sequence = unchecked((ushort)(queue.Sequence + _dutySequenceDelta)) };
    }
    public void ClearActionQueue() => world.ClearActionQueue();
    public void PulseHotbarAction(uint actionId) => _inner.PulseHotbarAction(actionId);

    public ActionUseResult TryUseAction(uint actionId, NativeActionKind actionKind, ResolvedActionTarget target)
    {
        FlushDueEffects();

        if (actionKind == NativeActionKind.Action
            && TryFindDutySlot(actionId, out var slotIndex))
        {
            return TryUseDutyAction(slotIndex, actionId, target);
        }

        return world.TryUseAction(actionId, actionKind, target);
    }

    private ActionUseResult TryUseDutyAction(int slotIndex, uint requestedActionId, ResolvedActionTarget target)
    {
        if (world.IsSourceLost)
            return ActionUseResult.Fail(ActionUseFailureKind.ActionManagerUnavailable, "Simulated world source lost");

        ref readonly var entry = ref _dutySlots[slotIndex];
        if (!entry.Snapshot.IsActive)
            return ActionUseResult.Fail(ActionUseFailureKind.UseActionFailed, $"Duty action {requestedActionId} is inactive");

        if (world.AnimationLock > 0f || world.CurrentCastingActionId() != 0)
            return ActionUseResult.Fail(ActionUseFailureKind.UseActionFailed, $"Duty action {requestedActionId} blocked by animation lock or cast");

        var nowMs = world.MonotonicTimeMs;
        if (ComputeLiveCooldownMs(in entry, nowMs) > 0f)
            return ActionUseResult.Fail(ActionUseFailureKind.UseActionFailed, $"Duty action {requestedActionId} is on cooldown");

        if (entry.Snapshot.MaxCharges > 0 && entry.Snapshot.CurrentCharges == 0)
            return ActionUseResult.Fail(ActionUseFailureKind.UseActionFailed, $"Duty action {requestedActionId} has no charges remaining");

        var effectiveActionId = entry.Snapshot.AdjustedActionId != 0 ? entry.Snapshot.AdjustedActionId : requestedActionId;
        _dutyActionUseHistory.Add(new DutyActionUseRecord(nowMs, effectiveActionId, target));

        if (SimulatedActionEffectDelayMs > 0)
        {
            _pendingEffects.Add(new PendingDutyActionEffect(
                nowMs + SimulatedActionEffectDelayMs,
                slotIndex,
                effectiveActionId,
                target));
        }
        else
        {
            ApplyDutyActionEffect(slotIndex, effectiveActionId, target, nowMs);
        }

        return ActionUseResult.Success;
    }

    private void ApplyDutyActionEffect(int slotIndex, uint effectiveActionId, ResolvedActionTarget target, long appliedAtMs)
    {
        ref var entry = ref _dutySlots[slotIndex];
        if (!entry.Configured)
            return;

        var snapshot = entry.Snapshot;
        if (snapshot.MaxCharges > 0 && snapshot.CurrentCharges > 0)
            snapshot = snapshot with { CurrentCharges = (byte)(snapshot.CurrentCharges - 1) };

        if (entry.RecastDurationMs > 0f)
        {
            entry.CooldownExpiresAtMs = appliedAtMs + (long)MathF.Ceiling(entry.RecastDurationMs);
            snapshot = snapshot with { CooldownRemainingMs = entry.RecastDurationMs };
        }

        entry.Snapshot = snapshot;
        _dutySequenceDelta = unchecked((ushort)(_dutySequenceDelta + 1));
        _pendingSequenceAdvance = true;
        _lastDutyActionId = effectiveActionId;
        entry.OnEffectApplied?.Invoke(world, effectiveActionId, target);
    }

    private bool TryFindDutySlot(uint spellId, out int slotIndex)
    {
        if (spellId == 0 || _validSlotCount == 0)
        {
            slotIndex = -1;
            return false;
        }

        for (var index = 0; index < _validSlotCount; index++)
        {
            ref readonly var entry = ref _dutySlots[index];
            if (!entry.Configured)
                continue;
            if (entry.Snapshot.ActionId == spellId || entry.Snapshot.AdjustedActionId == spellId)
            {
                slotIndex = index;
                return true;
            }
        }

        slotIndex = -1;
        return false;
    }

    private float ComputeLiveCooldownMs(in DutySlotEntry entry, long nowMs)
    {
        var remaining = entry.CooldownExpiresAtMs > nowMs
            ? (float)(entry.CooldownExpiresAtMs - nowMs)
            : 0f;

        var worldActionId = entry.Snapshot.AdjustedActionId != 0
            ? entry.Snapshot.AdjustedActionId
            : entry.Snapshot.ActionId;
        if (worldActionId != 0 && world.RecastGroup(worldActionId) is not null)
        {
            var worldCd = world.GetCooldownMs(worldActionId);
            if (float.IsFinite(worldCd))
                remaining = MathF.Max(remaining, worldCd);
        }

        return remaining;
    }
}
