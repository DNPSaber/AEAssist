using System.Numerics;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Services;

namespace AEAssist4.Simulation;

// 条件判定与效果施加：`SimulatedCombatWorld` 的这一部分。
public sealed partial class SimulatedCombatWorld
{
    // ── 可用性前提 ───────────────────────────────────────────────────
    //
    // 判定只有这一处实现。`IsReady` 与 `TryUseAction` 共用它——两处各判一遍就是两个可能不同的答案，
    // 正是本仓库反复在防的那一类。

    /// <summary>一条前提是否满足。判据只认世界自己持有的事实（量谱、状态表、玩家等级），不掷骰子。</summary>
    /// <remarks>
    /// 量谱那几条是职业无关的：它们只说"某个字段不低于／等于／不等于某个值"，字段怎么读由那个职业的
    /// `JobGaugeModel` 回答。所以这个函数里没有"诗人"——`SongActive` 就是"活动歌字段 ≠ 0"，
    /// 由 `SimulatedActionCondition.SongActive()` 声明出来，不是这里的一段分支。
    ///
    /// 读不到就判不满足：没有模型（未注册的职业、空量谱）或字段不属于当前职业时，条件一律不成立。
    /// 这与 ACR 侧"空量谱一律当作条件不成立"同口径（`frame.JobGauge?.Bard is { } gauge` 那种先判非空），
    /// 不能抛、也不能靠"默认值恰好等于 0"碰巧判对。
    ///
    /// 收 `gauge` 而不是自己读当前量谱：量谱那一项的条件要能对着一个指定的载荷快照判
    ///（`TryUseAction` 里状态条件读的是"本动作效果落下之前"那份），于是"读哪一刻"由调用方明说。
    /// 三条调用路径各自传什么写在调用点。
    /// </remarks>
    private bool ConditionMet(in SimulatedActionCondition condition, in JobGaugePayload gauge) =>
        condition.Kind switch
        {
            SimulatedConditionKind.OwnsStatus => OwnsStatus(condition.StatusId),
            SimulatedConditionKind.LacksStatus => !OwnsStatus(condition.StatusId),
            SimulatedConditionKind.ComboAfter => IsComboAfter(condition.StatusId),
            SimulatedConditionKind.InCombat => IsInCombat,
            SimulatedConditionKind.OwnsStatusOrGaugeAtLeast => OwnsStatus(condition.StatusId)
                || TryReadGaugeFieldOf(gauge, condition.Field.Id, out var resource) && resource >= condition.Value,
            // 二选一：两条里任意一条在身即可（"鹰眼或纷乱箭"）。两条都按 `OwnsStatus` 的同一份判据
            //（施加者必须是自己），不是另写一种"身上有"。
            SimulatedConditionKind.OwnsAnyStatus =>
                OwnsStatus(condition.StatusId) || OwnsStatus((uint)condition.Value),
            // 层数门（返场余音按尾声种类数取威力）：判据是"自己身上、施加者是自己"的同一份读数。
            SimulatedConditionKind.OwnsStatusWithStacks =>
                OwnedStatusStacks(condition.StatusId) >= condition.Value,
            SimulatedConditionKind.OwnsStatusWithExactStacks =>
                OwnedStatusStacks(condition.StatusId) == condition.Value,
            // 阈值 `Value` 是 int，字段读数也是 int（模型负责把 byte/long 安全地送过来）——
            // 比较不经过任何窄化，所以不会出现"超出 int 范围的读数被读成负数"那种判反。
            SimulatedConditionKind.GaugeAtLeast =>
                TryReadGaugeFieldOf(gauge, condition.Field.Id, out var atLeast) && atLeast >= condition.Value,
            SimulatedConditionKind.GaugeEquals =>
                TryReadGaugeFieldOf(gauge, condition.Field.Id, out var equal) && equal == condition.Value,
            SimulatedConditionKind.GaugeNotEquals =>
                TryReadGaugeFieldOf(gauge, condition.Field.Id, out var notEqual) && notEqual != condition.Value,
            _ => false,
        };

    private bool IsComboAfter(uint actionId) =>
        _comboActionId == actionId && _comboExpiresAtMs > _clock.ElapsedMs;

    /// <summary>
    /// 规格声明的全部前提是否满足；不满足时通过 <paramref name="unmet"/> 给出是哪一条——
    /// 只说"前提不满足"而不说是哪条，推演跑红时看不出该改什么。
    /// 若当前职业定义声明了 <see cref="IJobSimulationHooks"/>，先询问 <see cref="IJobSimulationHooks.EvaluateCondition"/>：
    /// 返回 <c>true</c>/<c>false</c> 时覆写结果，返回 <c>null</c> 时走通用前提表。
    /// </summary>
    private bool PreconditionsMet(in SimulatedActionSpec spec, out SimulatedActionCondition unmet) =>
        PreconditionsMet(spec, out unmet, out _);

    private bool PreconditionsMet(in SimulatedActionSpec spec, out SimulatedActionCondition unmet, out bool rejectedByHook)
    {
        rejectedByHook = false;
        if (_simulationHooks is { } hooks)
        {
            var decision = hooks.EvaluateCondition(spec.ActionId, HookWorldView);
            if (decision is true)
            {
                unmet = default;
                return true;
            }

            if (decision is false)
            {
                unmet = default;
                rejectedByHook = true;
                return false;
            }
        }

        // null = 这条规格没有前提（绝大多数动作如此），直接算满足。
        if (spec.Preconditions is not { } conditions)
        {
            unmet = default;
            return true;
        }

        // 按下标走，不用 foreach：`Preconditions` 的静态类型是 `IReadOnlyList<T>`，对它 foreach 会走
        // 接口的 `GetEnumerator()`——数组那个枚举器是结构体，经接口返回就得装箱，于是每帧一发、每发几十字节。
        // `IsReady` 在读帧路径上（`ReadActionEntry` 调它），而"回填零分配"是这个世界的硬口径之一，
        // `SteadyStatePublishingDoesNotAllocate` 会当场抓住（声明了前提的动作上，实测每帧 40 字节）。
        for (var index = 0; index < conditions.Count; index++)
        {
            var condition = conditions[index];
            if (ConditionMet(condition, CurrentGauge))
                continue;
            unmet = condition;
            return false;
        }

        unmet = default;
        return true;
    }

    /// <summary>
    /// "自己身上有某个状态"，判据与 `FrameQuery.HasOwnedStatus` 同一口径：挂载目标是自己、施加者也是自己。
    /// 施加者那一半不能省——同一个（目标, 状态）允许有多条（施加者不同），别人挂的那条不算"自己有"；
    /// 施加者读不到（null）同样不算。
    /// </summary>
    private bool OwnsStatus(uint statusId)
    {
        // 按（目标, 状态）找到那一条之后还要查施加者：同一条允许有多条（施加者不同）。
        var index = IndexOfStatus(_statuses, _statusCount, _player.ObjectId, statusId);
        return index >= 0 && _statuses[index].SourceObjectId == _player.ObjectId;
    }

    // 自己身上那条状态的层数；不在身（或施加者不是自己）报 0。
    private int OwnedStatusStacks(uint statusId)
    {
        var index = IndexOfStatus(_statuses, _statusCount, _player.ObjectId, statusId);
        return index >= 0 && _statuses[index].SourceObjectId == _player.ObjectId
            ? _statuses[index].Stacks ?? 1
            : 0;
    }

    /// <summary>把一条不满足的前提渲染成一句可读中文：带载荷（字段名、状态 id、阈值），不只打一个数字。</summary>
    /// <remarks>
    /// 这条是设计里的可读性要求：失败原因只报笼统的"不就绪"时，"前提挡的"与"复唱没走完"长得一样，
    /// 而这两件事的处置完全不同。字段名取 `SimulatedGaugeField.Name`（"活动歌""灵魂之声"…），
    /// 不在这里强转任何职业枚举——所以加职业时这个函数一个字都不用改。
    /// </remarks>
    private static string Describe(in SimulatedActionCondition condition) => condition.Kind switch
    {
        SimulatedConditionKind.OwnsStatus => $"身上有状态 {condition.StatusId}",
        SimulatedConditionKind.OwnsStatusWithStacks => $"身上状态 {condition.StatusId} 至少 {condition.Value} 层",
        // `Value` 里存的是第二条状态 id（见 `OwnsAnyStatus` 的注释）。
        SimulatedConditionKind.OwnsAnyStatus => $"身上有状态 {condition.StatusId} 或 {(uint)condition.Value}",
        SimulatedConditionKind.LacksStatus => $"身上没有状态 {condition.StatusId}",
        SimulatedConditionKind.ComboAfter => $"上一段连击为动作 {condition.StatusId}",
        SimulatedConditionKind.InCombat => "处于战斗状态",
        SimulatedConditionKind.OwnsStatusWithExactStacks => $"身上状态 {condition.StatusId} 恰为 {condition.Value} 层",
        SimulatedConditionKind.OwnsStatusOrGaugeAtLeast => $"身上有状态 {condition.StatusId} 或量谱 {condition.Field.Name} 不低于 {condition.Value}",
        SimulatedConditionKind.GaugeAtLeast => $"量谱 {condition.Field.Name} 不低于 {condition.Value}",
        // 不在这里强转任何职业枚举：字段名取 `SimulatedGaugeField.Name`（"活动歌""灵魂之声"…），
        // 数值就是载荷里的整数。职业侧想在日志里看到枚举名，由它自己的格式化负责。
        SimulatedConditionKind.GaugeEquals => $"量谱 {condition.Field.Name} 等于 {condition.Value}",
        SimulatedConditionKind.GaugeNotEquals => $"量谱 {condition.Field.Name} 不等于 {condition.Value}",
        _ => condition.Kind.ToString(),
    };


    // ── 咏唱与状态 ──────────────────────────────────────────────────

    private readonly record struct CapturedStatusSnapshot(
        float SnapshotMultiplier,
        double CriticalHitRate,
        double CriticalHitMultiplier,
        double DirectHitRate,
        double DirectHitMultiplier);

    private void AdvanceCast(long deltaMs)
    {
        if (_castingActionId == 0)
            return;
        if (IsActiveCastInterrupted())
        {
            CancelActiveCast(refundRecast: true);
            return;
        }
        _castRemainingMs = Math.Max(0, _castRemainingMs - deltaMs);
    }

    private bool IsActiveCastInterrupted()
    {
        if (_castingActionId == 0)
            return false;
        if (_sourceLost || IsPlayerActionLocked)
            return true;
        if (_player.IsMoving && _castRemainingMs > EffectiveSlidecastWindowMs)
        {
            MoveInterruptedCastCount++;
            if (!NextMoveInterruptIsEmergency)
                UnforcedMoveInterruptedCastCount++;
            NextMoveInterruptIsEmergency = false;
            return true;
        }
        if (_player.CurrentMp < ResourceCostOf(_activeCast.Spec))
            return true;
        return !IsActiveCastTargetValid();
    }

    private bool IsActiveCastTargetValid()
    {
        var target = _activeCast.Target;
        if (target.Kind != ResolvedActionTargetKind.ObjectId)
            return true;
        if (target.ObjectId == 0)
            return false;
        if (!TryReadLiveEntity(target.ObjectId, out var live))
            return false;
        var targetsDead = _activeCast.Spec.RequiresDeadPartyMember || _activeCast.Spec.RequiresDeadPlayer;
        return live.IsTargetable == true && live.IsDead == targetsDead;
    }

    private void CancelActiveCast(bool refundRecast)
    {
        if (_castingActionId == 0)
            return;
        var cast = _activeCast;
        _castingActionId = 0;
        _castRemainingMs = 0;
        _activeCast = default;
        _castGeneration++;
        if (refundRecast)
        {
            AdvanceRecastGroup(cast.MainRecastGroup, cast.MainRecastPerChargeMs);
            if (cast.UsedAdditionalGcd)
                AdvanceRecastGroup(_timing.GcdRecastGroup, cast.AdditionalGcdPerChargeMs);
        }
    }

    // 状态表的键是（挂载目标, 状态 id）——同一个状态挂在两个人身上是两条。
    private static int IndexOfStatus(ReadOnlySpan<StatusSnapshot> table, int count, ulong targetObjectId, uint statusId) =>
        IndexOfKey<StatusSnapshot, (ulong TargetObjectId, uint StatusId), StatusKeySelector>(table, count, (targetObjectId, statusId));

    private readonly struct StatusKeySelector : IKeySelector<StatusSnapshot, (ulong TargetObjectId, uint StatusId)>
    {
        public (ulong TargetObjectId, uint StatusId) Select(in StatusSnapshot item) => (item.TargetObjectId, item.StatusId);
    }

    private bool CanApplyStatus(ulong targetObjectId, in SimulatedAppliedStatus status)
    {
        // 已经挂着就刷新，不新增一条——真实游戏里同一个状态再次命中就是这个行为。
        if (IndexOfStatus(_statuses, _statusCount, targetObjectId, status.StatusId) >= 0)
            return true;
        return _statusCount < _statuses.Length;
    }

    // use 时刻即完成状态施加资格裁决（proc / 声明条件 / RefreshOnly）并随待落地项捕获，落地时刻只重放 ApplyStatus。
    // 状态延迟 `StatusLandDelayMs` 落地且持续时间从落地起算，使续期判据与 DoT 相位在同一时间轴上自洽。
    private bool ShouldApplyStatus(in SimulatedAppliedStatus status, ulong statusHost, bool procAllowed,
        in JobGaugePayload castGauge)
    {
        if (!procAllowed)
            return false;
        if (status.Condition is { } condition && !ConditionMet(condition, castGauge))
            return false;
        if (!status.RefreshOnly)
            return true;
        return IndexOfStatus(_statuses, _statusCount, statusHost, status.StatusId) >= 0;
    }

    private void ApplyStatus(ulong targetObjectId, in SimulatedAppliedStatus status) =>
        ApplyStatus(targetObjectId, in status, CaptureSnapshotFor(in status, targetObjectId));

    private void ApplyStatus(ulong targetObjectId, in SimulatedAppliedStatus status, in CapturedStatusSnapshot snapshot)
    {
        // 每次施加/刷新都换新实例号：旧实例上的 DoT/到期事件按号查不到，自然失效。
        var instanceId = ++_nextStatusInstance;
        var index = IndexOfStatus(_statuses, _statusCount, targetObjectId, status.StatusId);
        var isPermanent = SimulatedAppliedStatus.IsPermanentDuration(status.DurationMs);
        var reportsZeroRemaining = isPermanent || status.ReportsZeroRemainingMs;
        var duration = status.DurationMs;
        if (!isPermanent && status.MaximumExtendedDurationMs > 0 && index >= 0 && _statuses[index].SourceObjectId == _player.ObjectId)
            duration = Math.Min(status.MaximumExtendedDurationMs, duration + (_statuses[index].RemainingMs ?? 0));
        var expiresAtMs = isPermanent ? -1L : _clock.ElapsedMs + duration;
        var snapshotRemainingMs = reportsZeroRemaining ? 0L : duration;
        if (index >= 0)
        {
            _statuses[index] = _statuses[index] with
            {
                SourceObjectId = _player.ObjectId,
                RemainingMs = snapshotRemainingMs,
                Stacks = status.Stacks,
                CanDispel = status.CanDispel,
                IsPermanent = reportsZeroRemaining
            };
            // 刷新 = 重拍快照（旧面板作废），跳伤害计时也从头起算。
            _statusRuntimes[index] = RuntimeFor(status, snapshot, expiresAtMs, instanceId, reportsZeroRemaining);
            RecordStatusChange(DiagnosticStatusChange.Refreshed, status.StatusId, targetObjectId, snapshotRemainingMs);
            if (targetObjectId == _player.ObjectId)
                OnPlayerStatusAppliedForPositional(status.StatusId);
            if (targetObjectId != _player.ObjectId)
                EmitFrameEvent(CombatEventKind.StatusApplied, _player.ObjectId, status.StatusId, targetObjectId, status.Stacks > 0 ? (uint)status.Stacks : 1u);
            ScheduleStatusEvents(index);
            return;
        }

        // 若单次提交新增多条状态且中途表满，超容条目静默跳过以避免向调用方抛异常。
        if (_statusCount >= _statuses.Length)
            return;
        _statusRuntimes[_statusCount] = RuntimeFor(status, snapshot, expiresAtMs, instanceId, reportsZeroRemaining);
        _statuses[_statusCount++] = new StatusSnapshot(targetObjectId, status.StatusId, _player.ObjectId,
            snapshotRemainingMs, status.Stacks) { CanDispel = status.CanDispel, IsPermanent = reportsZeroRemaining };
        RecordStatusChange(DiagnosticStatusChange.Applied, status.StatusId, targetObjectId, snapshotRemainingMs);
        if (targetObjectId == _player.ObjectId)
            OnPlayerStatusAppliedForPositional(status.StatusId);
        if (targetObjectId != _player.ObjectId)
            EmitFrameEvent(CombatEventKind.StatusApplied, _player.ObjectId, status.StatusId, targetObjectId, status.Stacks > 0 ? (uint)status.Stacks : 1u);
        ScheduleStatusEvents(_statusCount - 1);
    }

    // 层数可以从"动作落下之前"的量谱取（光明神的最终乐章：尾声种类数 → 2964/3863 的层数）。
    // 读法与条件共用同一个字段读取；字段读不到时按 1 层（状态本身仍然挂上，只是没有层数加成）。
    private SimulatedAppliedStatus WithGaugeStacks(in SimulatedAppliedStatus status, in JobGaugePayload gauge)
    {
        if (status.StacksFromGauge.Id == SimulatedGaugeFieldId.None)
            return status;
        var stacks = TryReadGaugeFieldOf(gauge, status.StacksFromGauge.Id, out var value)
            ? Math.Clamp(value, 1, byte.MaxValue)
            : 1;
        return status with { Stacks = (byte)stacks };
    }

    // 动作准备结算时刻捕获两份 DoT 快照：增伤面板 + 暴击/直击发动率与倍率，避免 300ms 飞行延迟期间临期增益丢失。
    private CapturedStatusSnapshot CaptureSnapshotFor(in SimulatedAppliedStatus status, ulong targetObjectId)
    {
        if (status.Potency <= 0f)
            return default;
        var rates = CurrentHitRates();
        return new CapturedStatusSnapshot(
            DamageMultiplierFor(targetObjectId),
            rates.CriticalHitRate,
            rates.CriticalHitMultiplier,
            rates.DirectHitRate,
            rates.DirectHitMultiplier);
    }

    private static StatusRuntime RuntimeFor(in SimulatedAppliedStatus status, in CapturedStatusSnapshot snapshot,
        long expiresAtMs, uint instanceId, bool reportsZeroRemainingMs)
    {
        if (status.Potency <= 0f)
        {
            return StatusRuntime.None with
            {
                ExpiresAtMs = expiresAtMs,
                InstanceId = instanceId,
                MpPerTick = status.MpPerTick,
                ReportsZeroRemainingMs = reportsZeroRemainingMs
            };
        }
        return new StatusRuntime(snapshot.SnapshotMultiplier, status.Potency, status.TickIntervalMs, 0,
            snapshot.CriticalHitRate, snapshot.CriticalHitMultiplier, snapshot.DirectHitRate, snapshot.DirectHitMultiplier)
        {
            ExpiresAtMs = expiresAtMs,
            InstanceId = instanceId,
            ReportsZeroRemainingMs = reportsZeroRemainingMs
        };
    }

    // proc 的裁决。两条来源互斥，不是一个叠一个：
    //   * 声明了脚本（对应接缝非空）→ 只按脚本中对应 `SimulatedProcKind` 通道判；
    //   * 没声明脚本（或该接缝未覆盖）→ 按 `ProcPermille` 做概率采样。
    private bool ProcAllows(uint actionId, in SimulatedAppliedStatus status, int useOrdinal, int weaponUseOrdinal)
    {
        if (status.Proc != SimulatedProcKind.None
            && _procScript is { } procScript
            && procScript.TryEvaluateStatusProc(status.Proc, actionId, useOrdinal, weaponUseOrdinal) is { } scripted)
        {
            return scripted;
        }

        if (status.ProcPermille <= 0)
            return true;

        // 采样键 = (seed, 接缝, 绝对时刻, 这个动作自己的提交序号)。
        // - 绝对时刻而不是"第几次判定"：改切片粒度不该改运气（错配陷阱）。
        // - 这个动作自己的 `useOrdinal` 而不是全局序号：真机上每个技能各有一条独立判定，
        //   混用全局序号会让"多打一发别的技能"改变这一发的运气。
        return SimulatedProcSampler.Judge(
            ProcSeed,
            SimulatedProcSampler.SourceFor(status.Proc),
            _clock.ElapsedMs,
            useOrdinal,
            status.ProcPermille,
            SimulatedProcSampler.Permille);
    }

    // 消耗自己身上的状态（辉煌箭吃鹰眼与纷乱箭）。判据与 `OwnsStatus` 同一条：目标是自己、施加者也是自己；
    // 别人挂的同 id 状态不算"自己的 proc"，不能替它吃掉。
    //
    // `ConsumeOnlyFirstAvailableStatus` = 按 `ConsumedStatuses` 的顺序只吃第一个还挂着的，
    // 其余保留。辉煌箭/影噬箭靠它实现真机语义：纷乱箭优先、没有纷乱箭才吃鹰眼，不能一次双吃——
    // 两者同存时第二发仍可用鹰眼（FFLogs 的移除事件与官方纷乱箭说明一致）。
    private void ConsumeStatuses(in SimulatedActionSpec spec)
    {
        if (spec.ConsumedStatuses is not { } consumed)
            return;
        for (var index = 0; index < consumed.Count; index++)
        {
            if (spec.ConsumeOnlyFirstAvailableStatus
                && IndexOfOwnedStatus(consumed[index]) < 0)
            {
                continue;
            }

            RemoveOwnedStatus(consumed[index]);
            if (spec.ConsumeOnlyFirstAvailableStatus)
                return;
        }
    }

    // 自己身上这条状态的下标；没有则 -1。判据与 `RemoveOwnedStatus` / `OwnsStatus` 一致。
    private int IndexOfOwnedStatus(uint statusId)
    {
        var index = IndexOfStatus(_statuses, _statusCount, _player.ObjectId, statusId);
        return index >= 0 && _statuses[index].SourceObjectId == _player.ObjectId ? index : -1;
    }

    // `_statuses` 与 `_statusRuntimes` 同下标同生命周期，删除时必须同步压缩。
    private void RemoveOwnedStatus(uint statusId, bool singleStack = false)
    {
        var index = IndexOfStatus(_statuses, _statusCount, _player.ObjectId, statusId);
        if (index < 0 || _statuses[index].SourceObjectId != _player.ObjectId)
            return;
        if (singleStack && _statuses[index].Stacks is > 1 and { } stacks)
        {
            _statuses[index] = _statuses[index] with { Stacks = (byte)(stacks - 1) };
            return;
        }
        RecordStatusChange(DiagnosticStatusChange.Removed, _statuses[index].StatusId,
            _statuses[index].TargetObjectId, remainingMs: null);
        RemoveStatusAt(index);
    }

    private void DispelTargetStatus(ulong targetObjectId)
    {
        for (var index = 0; index < _statusCount; index++)
        {
            var status = _statuses[index];
            if (status.TargetObjectId != targetObjectId || status.CanDispel != true)
                continue;
            RecordStatusChange(DiagnosticStatusChange.Removed, status.StatusId, targetObjectId, remainingMs: null);
            RemoveStatusAt(index);
            return;
        }
    }

    // 死亡清空玩家自身状态（保留目标身上的 DoT 与复唱表），同步压缩 `_statuses` 与 `_statusRuntimes`。
    private void ClearPlayerStatuses()
    {
        var playerId = _player.ObjectId;
        var kept = 0;
        for (var index = 0; index < _statusCount; index++)
        {
            if (_statuses[index].TargetObjectId == playerId)
            {
                // 死亡清 buff：每一条都在此刻被移除（诊断时间轴只记录，不改下面这条搬运）。
                var removed = _statuses[index];
                RecordStatusChange(DiagnosticStatusChange.Removed, removed.StatusId,
                    removed.TargetObjectId, remainingMs: null);
                OnPlayerStatusRemovedForPositional(removed.StatusId);
                if (removed.SourceObjectId != playerId)
                {
                    EmitFrameEvent(CombatEventKind.StatusRemoved, removed.SourceObjectId ?? 0UL,
                        removed.StatusId, removed.TargetObjectId, removed.Stacks is > 0 ? removed.Stacks.Value : 1u);
                }
                continue;
            }
            if (kept != index)
            {
                _statuses[kept] = _statuses[index];
                _statusRuntimes[kept] = _statusRuntimes[index];
            }

            kept++;
        }

        _statusCount = kept;
    }
}

