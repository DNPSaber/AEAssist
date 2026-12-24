using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;

namespace AEAssist4.Simulation;

// 职业定义模拟扩展钩子与自管量谱适配面：`SimulatedCombatWorld` 的这一部分。
// 未声明钩子的职业不会构造适配器，也不会触发任何额外调用。
public sealed partial class SimulatedCombatWorld
{
    private HookWorldViewAdapter? _hookWorldView;
    private HookWorldMutatorAdapter? _hookWorldMutator;
    private ulong _hookActionTargetObjectId;
    private bool _hasHookCastGauge;
    private JobGaugePayload _hookCastGauge;

    private ISimulatedWorldView HookWorldView => _hookWorldView ??= new HookWorldViewAdapter(this);
    private ISimulatedWorldMutator HookWorldMutator => _hookWorldMutator ??= new HookWorldMutatorAdapter(this);

    /// <summary>按自定义槽位读取当前职业定义自管量谱字段；无模型或槽位未声明时返回 false。</summary>
    public bool TryReadCustomGaugeField(byte slot, out int value)
    {
        if (_gaugeModel is null)
        {
            value = 0;
            return false;
        }

        return _gaugeModel.TryReadCustomField(slot, out value);
    }

    /// <summary>按自定义槽位写入当前职业定义自管量谱字段；若声明了元数据则校验槽位存在性与值域上下界。</summary>
    public bool TryWriteCustomGaugeField(byte slot, int value)
    {
        if (_gaugeModel is null)
            return false;

        var metadata = _gaugeModel.CustomGaugeFields;
        if (metadata.Count == 0 && _jobWorld is not null)
            metadata = _jobWorld.CustomGaugeFields;

        if (metadata.Count > 0)
        {
            var found = false;
            for (var index = 0; index < metadata.Count; index++)
            {
                var field = metadata[index];
                if (field.Slot != slot)
                    continue;
                if (value < field.MinValue || value > field.MaxValue)
                    return false;
                found = true;
                break;
            }

            if (!found)
                return false;
        }

        return _gaugeModel.TryWriteCustomField(slot, value);
    }

    /// <summary>向本地玩家施加指定状态（委托内部状态运行时）。</summary>
    public void ApplyPlayerStatus(uint statusId, long durationMs, byte stacks = 1)
    {
        if (statusId == 0 || durationMs <= 0)
            return;
        var status = new SimulatedAppliedStatus(statusId, durationMs, Stacks: Math.Max((byte)1, stacks), Side: SimulatedStatusSide.Self);
        ApplyStatus(_player.ObjectId, status);
    }

    /// <summary>移除本地玩家身上由自身施加的指定状态（委托内部状态运行时）。</summary>
    public void RemovePlayerStatus(uint statusId, bool singleStack = false)
    {
        if (statusId == 0)
            return;
        RemoveOwnedStatus(statusId, singleStack);
    }

    private int CountActiveHostileTargets()
    {
        var count = 0;
        for (var index = 0; index < _entityCount; index++)
        {
            var snapshot = _entities[index].Snapshot;
            if (snapshot.IsHostile == true && snapshot.IsDead != true && snapshot.IsTargetable != false)
                count++;
        }

        return count;
    }

    private ulong ResolveHookTargetObjectId() =>
        _hookActionTargetObjectId != 0 ? _hookActionTargetObjectId : _currentTarget.ObjectId ?? 0;

    private int IndexOfOwnedTargetStatus(uint statusId)
    {
        var targetId = ResolveHookTargetObjectId();
        if (targetId == 0)
            return -1;
        var index = IndexOfStatus(_statuses, _statusCount, targetId, statusId);
        return index >= 0 && _statuses[index].SourceObjectId == _player.ObjectId ? index : -1;
    }

    private void RemoveOwnedTargetStatus(uint statusId)
    {
        var index = IndexOfOwnedTargetStatus(statusId);
        if (index < 0)
            return;
        RecordStatusChange(DiagnosticStatusChange.Removed, _statuses[index].StatusId,
            _statuses[index].TargetObjectId, remainingMs: null);
        RemoveStatusAt(index);
    }

    // 钩子只读视图适配器：与写入面隔离，避免钩子绕过受控接口修改世界状态。
    private sealed class HookWorldViewAdapter(SimulatedCombatWorld world) : ISimulatedWorldView
    {
        public long NowMs => world._clock.ElapsedMs;
        public byte PlayerLevel => world.EffectivePlayerLevel;
        public uint PlayerMp => world._player.CurrentMp;
        public bool InCombat => world.IsInCombat;
        public int TargetCount => world.CountActiveHostileTargets();
        public bool HasPlayerStatus(uint statusId) => world.OwnsStatus(statusId);
        public int PlayerStatusStacks(uint statusId) => world.OwnedStatusStacks(statusId);

        public long PlayerStatusRemainingMs(uint statusId)
        {
            var index = world.IndexOfOwnedStatus(statusId);
            return index >= 0 ? Math.Max(0L, world._statuses[index].RemainingMs ?? 0L) : 0L;
        }

        public bool HasTargetStatus(uint statusId) => world.IndexOfOwnedTargetStatus(statusId) >= 0;

        public long TargetStatusRemainingMs(uint statusId)
        {
            var index = world.IndexOfOwnedTargetStatus(statusId);
            return index >= 0 ? Math.Max(0L, world._statuses[index].RemainingMs ?? 0L) : 0L;
        }

        public uint LastComboActionId =>
            world._comboExpiresAtMs > world._clock.ElapsedMs ? world._comboActionId : 0u;

        public bool LastActionMatchedCombo => world._lastActionMatchedCombo;

        public bool TryReadGaugeField(SimulatedGaugeFieldId field, out int value) =>
            world._hasHookCastGauge
                ? world.TryReadGaugeFieldOf(world._hookCastGauge, field, out value)
                : world.TryReadGaugeField(field, out value);

        public bool TryReadCustomGaugeField(byte slot, out int value) =>
            world.TryReadCustomGaugeField(slot, out value);

        public bool LastActionDealtCriticalHit => world._lastActionDealtCriticalHit;
    }

    // 钩子受控写入适配器：只在动作结算后传递给 ApplyAfterAction。
    private sealed class HookWorldMutatorAdapter(SimulatedCombatWorld world) : ISimulatedWorldMutator
    {
        public void ApplyPlayerStatus(uint statusId, long durationMs, byte stacks = 1)
        {
            if (statusId == 0 || durationMs <= 0)
                return;
            var status = new SimulatedAppliedStatus(statusId, durationMs, Stacks: Math.Max((byte)1, stacks), Side: SimulatedStatusSide.Self);
            world.ApplyStatus(world._player.ObjectId, status);
        }

        public void RemovePlayerStatus(uint statusId, bool singleStack = false)
        {
            if (statusId == 0)
                return;
            world.RemoveOwnedStatus(statusId, singleStack);
        }

        public void ApplyTargetStatus(uint statusId, long durationMs, byte stacks = 1)
        {
            var targetId = world.ResolveHookTargetObjectId();
            if (targetId == 0 || statusId == 0 || durationMs <= 0)
                return;
            var status = new SimulatedAppliedStatus(statusId, durationMs, Stacks: Math.Max((byte)1, stacks), Side: SimulatedStatusSide.Target);
            world.ApplyStatus(targetId, status);
        }

        public void RemoveTargetStatus(uint statusId)
        {
            if (statusId == 0)
                return;
            world.RemoveOwnedTargetStatus(statusId);
        }

        public void ModifyMp(long delta)
        {
            if (delta != 0)
                world.RestoreMp(delta);
        }

        public void AdvanceActionRecastMs(uint actionId, long advanceMs)
        {
            if (advanceMs > 0 && world.TryFindSpec(actionId, out var spec))
                world.AdvanceRecastGroup(world.RecastGroupOf(spec), advanceMs);
        }

        public bool TryWriteCustomGaugeField(byte slot, int value) =>
            world.TryWriteCustomGaugeField(slot, value);
    }
}
