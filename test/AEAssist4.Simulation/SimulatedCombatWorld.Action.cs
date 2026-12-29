using System.Numerics;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Services;

namespace AEAssist4.Simulation;

// 动作可用性读数与提交：`SimulatedCombatWorld` 的这一部分。
public sealed partial class SimulatedCombatWorld
{
    /// <summary>滑步窗口（毫秒）：读条剩余不超过该值时移动不打断咏唱。</summary>
    public const long SlidecastWindowMs = 500;

    /// <summary>可选滑步窗口覆写（毫秒）；为 null 时使用默认 <see cref="SlidecastWindowMs"/>。</summary>
    public long? SlidecastWindowOverrideMs { get; set; }

    /// <summary>当前生效的滑步窗口（毫秒）。</summary>
    public long EffectiveSlidecastWindowMs => SlidecastWindowOverrideMs ?? SlidecastWindowMs;

    /// <summary>读条完成后的动作硬直（毫秒，俗称读条税）。</summary>
    public const float PostCastAnimationLockMs = 100f;

    // 对齐 `MemApiAction.GcdQueueLeadMs`：仅在当前 GCD 剩余处于队列前瞻窗内时接受预入队。
    private const float GcdQueueLeadMs = 450f;

    private readonly record struct ActiveCastState(
        uint ActionId,
        SimulatedActionSpec Spec,
        ResolvedActionTarget Target,
        ulong StatusTarget,
        long TotalCastMs,
        ushort MainRecastGroup,
        long MainRecastPerChargeMs,
        bool UsedAdditionalGcd,
        long AdditionalGcdPerChargeMs);

    // 就绪判据：未失联 + 未锁行动 + 已声明 + 复唱就绪 + 无动画锁/咏唱 + 非移动硬读条 + 资源够 + 等级够 + 前提满足。
    // 对齐 `MemApiAction.IsReady`（`GetActionStatus == 0`），其中 `PreconditionsMet` 与 `TryUseAction` 共用实现。
    public bool IsReady(uint spellId) =>
        !_sourceLost
        && !IsPlayerActionLocked
        && TryFindSpec(spellId, out var spec)
        && RecastReadyInMs(spec) <= 0
        && _animationLockMs <= 0f
        && _castingActionId == 0
        && (!_player.IsMoving || EffectiveCastMs(spec) == 0)
        && _player.CurrentMp >= ResourceCostOf(spec)
        && IsLevelEnoughFor(spec)
        && PreconditionsMet(spec, out _);

    // 使用条件（不含复唱、读条/动画锁）：对齐真实适配器关掉 checkRecastActive/checkCastingActive 后的判定。
    // targetSelf 只影响原生目标校验；模拟器的使用条件不包含目标校验，保留参数与真实适配器同形。
    public bool AreUseConditionsMet(uint spellId, bool targetSelf = false)
    {
        _ = targetSelf;
        return !_sourceLost
            && !IsPlayerActionLocked
            && TryFindSpec(spellId, out var spec)
            && (!_player.IsMoving || EffectiveCastMs(spec) == 0)
            && _player.CurrentMp >= ResourceCostOf(spec)
            && IsLevelEnoughFor(spec)
            && PreconditionsMet(spec, out _);
    }

    public bool CanQueueGcd(uint spellId, float cooldownRemainingMs, ulong targetObjectId = 0xE000_0000)
        => CanQueueGcd(spellId, cooldownRemainingMs, targetObjectId, ignoreActionQueued: false);

    public bool CanQueueGcd(uint spellId, float cooldownRemainingMs, ulong targetObjectId, bool ignoreActionQueued)
    {
        if (_sourceLost || IsPlayerActionLocked || _animationLockMs > 0f || _castingActionId != 0
            || (!ignoreActionQueued && _hasQueuedAction))
            return false;
        if (!(cooldownRemainingMs is >= 0f and <= GcdQueueLeadMs))
            return false;
        if (!TryFindSpec(spellId, out var spec) || spec.Kind != SimulatedActionKind.Gcd)
            return false;

        var readyInMs = RecastReadyInMs(spec);
        var gcdRemaining = GetRemainingGCDMs();
        if (!(gcdRemaining is > 0f and <= GcdQueueLeadMs)
            || readyInMs > gcdRemaining + 1f
            || cooldownRemainingMs > gcdRemaining + 1f)
            return false;

        if (_player.IsMoving && EffectiveCastMs(spec) > 0)
            return false;
        if (_player.CurrentMp < ResourceCostOf(spec) || !IsLevelEnoughFor(spec) || !PreconditionsMet(spec, out _))
            return false;
        if (targetObjectId is not (0 or 0xE000_0000)
            && TryReadActionUsableOnTarget(targetObjectId, spec.ActionId, out var targetAccepted)
            && !targetAccepted)
            return false;
        return true;
    }

    public void ClearActionQueue()
    {
        _hasQueuedAction = false;
        _queuedAction = default;
    }

    public ActionQueueRead? ReadActionQueue() =>
        _sourceLost
            ? null
            : _hasQueuedAction && _queuedAction.Kind is NativeActionKind.Action or NativeActionKind.ExactAction
                ? new ActionQueueRead(_queuedAction.ResolvedActionId, _queuedAction.Target.ObjectId, _actionSequence)
                : new ActionQueueRead(0, 0, _actionSequence);

    /// <summary>累计经 <see cref="TryCancelCast"/> 主动打断的玩家读条次数。</summary>
    public int CancelledCastCount { get; private set; }

    public void SuppressCombatActions(ulong expectedPlayerId) => SuppressCombatActions(expectedPlayerId, cancelCast: true);

    public void SuppressPendingCombatActions(ulong expectedPlayerId) => SuppressCombatActions(expectedPlayerId, cancelCast: false);

    private void SuppressCombatActions(ulong expectedPlayerId, bool cancelCast)
    {
        if (_sourceLost || _player.ObjectId != expectedPlayerId)
            return;
        CancelQueuedAction();
        if (cancelCast)
            CancelActiveCast(refundRecast: true);
    }

    public bool TryCancelCast(ulong expectedPlayerId)
    {
        if (_sourceLost || _player.ObjectId != expectedPlayerId || _castingActionId == 0)
            return false;

        CancelQueuedAction();
        CancelActiveCast(refundRecast: true);
        CancelledCastCount++;
        return true;
    }

    // GCD 的两个读数就是 GCD 复唱组自己的读数（真实适配器也是这么读的：GetRecastTimeForGroup(57) 与
    // GetRecastGroupDetail(57)->Elapsed）。一组还没被碰过时报"_gcdDurationMs / 剩余 0"。
    public float GetGCDDurationMs() => GroupRecast(_timing.GcdRecastGroup) is { } state
        ? state.PerChargeMs
        : _gcdDurationMs;

    public float GetRemainingGCDMs() => GroupRecast(_timing.GcdRecastGroup) is { } state
        ? MathF.Max(0f, state.ReadyInMs)
        : 0f;

    public float GetCooldownMs(uint spellId) => TryFindSpec(spellId, out var spec)
        ? RecastReadyInMs(spec)
        : UnavailableDurationMs;

    public float GetNextChargeMs(uint spellId) => TryFindSpec(spellId, out var spec)
        ? RecastOf(spec).NextChargeInMs
        : UnavailableDurationMs;

    // 单次复唱时长（不是剩余）。多充能技能报的是单层时长，不是攒满一条的时间。
    // GCD 优先读复唱组里那条已经落定的 `PerChargeMs`：它是在"用掉一层"之前按当时的 Repertoire
    // 算出来的；事后 Repertoire 变了不能把这一发的总时长重算成另一个数。
    public TimeSpan GetRecastTime(uint spellId)
    {
        if (!TryFindSpec(spellId, out var spec))
            return TimeSpan.Zero;
        if (spec.Kind == SimulatedActionKind.Gcd && !spec.UsesAdditionalGlobalCooldown
            && GroupRecast(_timing.GcdRecastGroup) is { } state && state.ReadyInMs > 0)
            return TimeSpan.FromMilliseconds(state.PerChargeMs);
        return TimeSpan.FromMilliseconds(PerChargeOf(spec));
    }

    public uint CurrentCharges(uint spellId) => TryFindSpec(spellId, out var spec) ? RecastOf(spec).Charges : 0u;

    public int MaxCharges(uint spellId) => TryFindSpec(spellId, out var spec) ? spec.Charges : 0;

    public uint CheckActionChange(uint spellId) => ResolveActionId(spellId);

    public ActionRangeCheck CheckActionRange(uint spellId, ResolvedActionTarget frozenTarget)
    {
        // 地面指向动作：坐标是玩家自己瞄的，射程由游戏在真正施加时夹取——模拟环境里同样不判，
        // 与真实适配器一致（它也在这一支直接返回 Ok）。
        if (frozenTarget.Kind == ResolvedActionTargetKind.Location)
            return ActionRangeCheck.Ok;
        // 未声明这一档和真实适配器里"Action 表查不到这一行"是同一件事，都报 TargetUnresolved。
        if (!TryFindSpec(spellId, out var spec))
            return ActionRangeCheck.TargetUnresolved;
        if (!TryReadLiveEntity(frozenTarget.ObjectId, out var entity) || entity.PositionYalms is not { } position)
            return ActionRangeCheck.TargetUnresolved;

        // 水平（X/Z）碰撞箱边缘距离：中心距减去玩家与目标的碰撞箱半径，对齐 `FrameQuery.HitboxDistanceYalms` 与游戏射程判定。
        var dx = _player.PositionYalms.X - position.X;
        var dz = _player.PositionYalms.Z - position.Z;
        var centerDistance = MathF.Sqrt((dx * dx) + (dz * dz));
        var hitboxDistance = MathF.Max(0f, centerDistance - (_player.HitboxRadiusYalms + (entity.HitboxRadiusYalms ?? 0f)));
        if (hitboxDistance > GetActionRange(spellId))
            return ActionRangeCheck.OutOfRange;
        return IsLineOfSightBlocked(frozenTarget.ObjectId)
            ? ActionRangeCheck.LineOfSightBlocked
            : ActionRangeCheck.Ok;
    }

    // 提交动作时状态可能尚未落地，等到实际取消时刻再按 statusId 移除。
    public void ScheduleOwnedStatusRemoval(uint statusId, long delayMs) =>
        Enqueue(WorldEventKind.RemoveOwnedStatus, _clock.ElapsedMs + delayMs, (int)statusId);

    public float GetActionRange(uint spellId) => TryFindSpec(spellId, out var spec) ? spec.RangeYalms : 0f;

    public ushort? RecastGroup(uint spellId) => TryFindSpec(spellId, out var spec) ? spec.RecastGroup : null;

    public bool? IsGcdAction(uint spellId) => TryFindSpec(spellId, out var spec) ? spec.Kind == SimulatedActionKind.Gcd : null;

    public uint CurrentCastingActionId() => _castingActionId;

    public BattleCastRead? ReadCurrentCast() => _sourceLost || _castingActionId == 0
        ? null
        : new BattleCastRead(_activeCast.ActionId, 1, _activeCast.Target.Kind == ResolvedActionTargetKind.ObjectId ? _activeCast.Target.ObjectId : 0UL, false);

    public long GetCastTimeMs(uint spellId) => TryFindSpec(spellId, out var spec) ? EffectiveCastMs(spec) : 0;

    // 读条时间吃两层：满级咏唱速度公式（`CastMsForSpellSpeed`）× 量谱动作速度倍率（诗人 Repertoire 同时覆盖 cast 与 recast）。
    private long EffectiveCastMs(in SimulatedActionSpec spec)
    {
        if (spec.CastMs <= 0 || HasActionStatus(spec.InstantCastStatus))
            return 0;
        var scaledBase = _spellSpeed is { } spellSpeed
            ? SimulatedActionTiming.CastMsForSpellSpeed(spec.CastMs, spellSpeed)
            : (float)spec.CastMs;
        var castMs = Math.Max(1, (long)(scaledBase * ActionSpeedMultiplier));
        return Math.Max(0, _simulationHooks?.AdjustCastMs(spec.ActionId, castMs, HookWorldView) ?? castMs);
    }

    private bool HasActionStatus(uint id) => id != 0 && IndexOfOwnedStatus(id) >= 0;

    private uint ResourceCostOf(in SimulatedActionSpec spec) => HasActionStatus(spec.FreeResourceStatus) ? 0 : spec.ResourceCost;

    private void RestoreMp(long amount)
    {
        _player = _player with { CurrentMp = ClampHp(_player.CurrentMp + amount, _player.MaxMp) };
        SyncPlayerToParty();
    }

    /// <summary>
    /// 提交一个动作。校验全过才改状态：任何一条不过都是一个字段都不改，并返回带原因的失败——
    /// "什么都没做但报成功"会让调用方以为发出去了，那是最坏的一种模拟。
    ///
    /// <para>
    /// 冷却还差一点（在 <see cref="QueueWindowMs"/> 以内）时接受并排进队列，到点再真正放出来，
    /// 与游戏的动作队列同一条语义——真机的 `UseAction` 在这个窗口里返回 true 而不是 false。
    /// 详见 <c>SimulatedCombatWorld.Queue.cs</c>。
    /// </para>
    /// </summary>
    public ActionUseResult TryUseAction(uint actionId, NativeActionKind actionKind, ResolvedActionTarget target) =>
        TryUseActionCore(actionId, actionKind, target, allowQueue: true);

    // 提交的实现。`allowQueue` 只在"从队列放出来"那条路径上为 false——否则放出来的那一发若仍差一点
    // 时间，会把自己重新排进队列，于是同一个动作永远在队列里打转、一次也不落地。
    private ActionUseResult TryUseActionCore(
        uint actionId, NativeActionKind actionKind, ResolvedActionTarget target, bool allowQueue,
        uint? resolvedActionId = null)
    {
        // 来源整体不可用 = 环境没起来，与"这个动作没声明"分开报，调用方才能分辨是哪一类问题。
        if (_sourceLost)
            return Fail(actionId, ActionUseFailureKind.ActionManagerUnavailable, "simulated source loss");

        var resolved = resolvedActionId ?? ResolveActionId(actionId);
        if (ActionUseResult.CheckExactActionId(actionKind, actionId, resolved) is { } changed)
        {
            LastFailureActionId = actionId;
            LastFailureReason = changed.FailureReason;
            return changed;
        }

        // 锁行动：真机上这一发连按键都发不出去（不是"发了被拒"）。报在技能表之前，因为它与
        // "这个动作认不认识"无关——被锁的时候所有动作都同一个答案。
        if (IsPlayerActionLocked)
            return Fail(actionId, ActionUseFailureKind.UseActionFailed, "玩家被锁行动（时间轴窗口）");

        // ── ① 校验 ──
        if (!TryFindSpecResolved(resolved, out var spec))
            return Fail(actionId, ActionUseFailureKind.UseActionFailed, $"动作 {actionId} 不在模拟世界的技能表里");

        // 提交时说的种类要与声明的一致（宿主给的是 intent 的种类，声明是世界这边的真相）。
        // 对不上说明场景把某一个动作声明错了类别，当场报出来比照着一个错的走强。
        var itemPath = actionKind is NativeActionKind.Item or NativeActionKind.Potion;
        if (itemPath != (spec.Kind is SimulatedActionKind.Item or SimulatedActionKind.Potion))
            return Fail(actionId, ActionUseFailureKind.UseActionFailed, $"动作 {actionId} 的类别与声明不符");

        // 等级与前提在通用的 `IsReady` 之前单独判一次，为的是让 `LastFailureReason` 指名道姓：
        // 只靠 `IsReady` 返回 false，拒绝原因会是笼统的"不就绪"，推演跑红时没人能立刻看出是等级挡的还是
        // 前提挡的。判据仍与 `IsReady` 共用同一份实现（等级走 `IsLevelEnoughFor`，前提走 `PreconditionsMet`），
        // 这里只是把"哪一项没过"多报一句——不是第二套判定。
        if (!IsLevelEnoughFor(spec))
            return Fail(actionId, ActionUseFailureKind.UseActionFailed,
                $"动作 {actionId} 等级不够：需要 {spec.Level}，当前 {EffectivePlayerLevel}");
        if (!PreconditionsMet(spec, out var unmet, out var rejectedByHook))
            return Fail(actionId, ActionUseFailureKind.UseActionFailed,
                rejectedByHook ? $"动作 {actionId} 职业模拟条件不满足" : $"动作 {actionId} 前提不满足：{Describe(unmet)}");

        // 资源不随时间变化，不能靠排队绕过：不够就是失败，排进去只会在放出来那一刻再失败一次，
        // 而宿主那时已经收到过"成功"，它不会再等一个它没预期的失败。
        var mpCost = ResourceCostOf(spec);
        if (_player.CurrentMp < mpCost)
            return Fail(actionId, ActionUseFailureKind.UseActionFailed, $"动作 {actionId} 当前不就绪");

        if (!TryValidateTarget(spec, target, out var targetFailure))
            return Fail(actionId, ActionUseFailureKind.TargetResolutionFailed, targetFailure);

        // 状态挂载点：按对象解析出来的目标就是它自己；地面指向的提交没有对象，落到玩家身上。
        var statusTarget = target.Kind == ResolvedActionTargetKind.ObjectId ? target.ObjectId : _player.ObjectId;

        // DoT 黑名单是目标数据（时间轴的 `dotBlacklist`），必须在改状态之前拒绝：
        // 先扣复唱、再静默不挂 DoT 会让调用方以为这一发成立，而实际什么都没铺。
        // 只挡"挂到目标身上的、有跳伤的"状态；自身 buff 与纯 debuff 不受影响。
        // 排队路径也先过它：排进去再在放出来那一刻才失败，等于让宿主先收到"成功"再收到一个它没预期的失败。
        if (BlockedDotStatusId(spec, statusTarget) is var blockedStatusId && blockedStatusId != 0)
            return Fail(actionId, ActionUseFailureKind.TargetResolutionFailed,
                $"目标 {statusTarget} 在 DoT 黑名单里，不能施加 {blockedStatusId}");

        if (itemPath && ItemRecastElapsedMs(spec.ActionId) is not null)
            return Fail(actionId, ActionUseFailureKind.UseActionFailed, $"道具 {actionId} 仍在复唱中");

        var castMs = EffectiveCastMs(spec);
        if (castMs > 0 && _player.IsMoving)
            return Fail(actionId, ActionUseFailureKind.UseActionFailed, $"动作 {actionId} 移动中无法读条");

        // 冷却剩余在队列窗口（`QueueWindowMs`）内时按原生单槽动作队列接收并延迟放出，窗口外或道具拒绝。
        var waitMs = UsableInMs(spec);
        if (waitMs > 0)
        {
            if (itemPath || !allowQueue || waitMs > QueueWindowMs)
                return Fail(actionId, ActionUseFailureKind.UseActionFailed, $"动作 {actionId} 当前不就绪");
            if (_hasQueuedAction)
            {
                return Fail(actionId, ActionUseFailureKind.UseActionFailed,
                    $"动作 {actionId} 当前不就绪：动作队列已有 {_queuedAction.ActionId} 在等待");
            }

            Enqueue(actionId, actionKind, in spec, target, waitMs);
            return ActionUseResult.Success;
        }

        var instantProcCount = spec.AppliedStatuses?.Count ?? 0;
        Span<bool> precheckedProcs = instantProcCount <= ProcBitmapInline
            ? stackalloc bool[ProcBitmapInline] : new bool[instantProcCount];
        if (!TryPrecheckStatusCapacity(actionId, in spec, statusTarget, CurrentGauge, castMs > 0, precheckedProcs, out var capacityFailure))
            return Fail(actionId, ActionUseFailureKind.UseActionFailed, capacityFailure);

        // ── ② 改状态 ──
        if (castMs > 0)
        {
            var mainGroup = RecastGroupOf(spec);
            var mainPerCharge = PerChargeOf(spec);
            var additionalGcdPerCharge = UseRecastCharge(spec);
            _castingActionId = actionId;
            _castRemainingMs = castMs;
            _castGeneration++;
            _activeCast = new ActiveCastState(
                actionId,
                spec,
                target,
                statusTarget,
                castMs,
                mainGroup,
                mainPerCharge,
                spec.UsesAdditionalGlobalCooldown,
                additionalGcdPerCharge);
            ScheduleCastEvent(_castGeneration);
            LastActionId = actionId;
            LastFailureActionId = 0;
            LastFailureReason = null;
            return ActionUseResult.Success;
        }

        if (itemPath)
            StartItemRecast(actionId, spec);
        else
            UseRecastCharge(spec);

        var animationLockMs = _defaultAnimationLockOverrideMs is { } lockOverride
            && spec.AnimationLockMs == SimulatedActionTiming.DefaultAnimationLockMs
            ? lockOverride
            : spec.AnimationLockMs;
        if (animationLockMs > 0)
            _animationLockMs = MathF.Max(_animationLockMs, animationLockMs);

        ScheduleAnimationLockEvent();
        SettleActionEffects(actionId, in spec, statusTarget, consumedInstantStatus: spec.CastMs > 0, precheckedProcs,
            hasTargetLocation: target.Kind == ResolvedActionTargetKind.Location,
            targetLocation: target.Kind == ResolvedActionTargetKind.Location ? target.Location : default);
        return ActionUseResult.Success;
    }

    private bool TryPrecheckStatusCapacity(uint actionId, in SimulatedActionSpec spec, ulong statusTarget,
        in JobGaugePayload gauge, bool deferProcsToCastComplete, Span<bool> procAllowedOut, out string failureReason)
    {
        var appliedStatuses = spec.AppliedStatuses;
        if (appliedStatuses is null)
        {
            failureReason = string.Empty;
            return true;
        }

        var useOrdinal = StorageSlotOf(spec, out var useSlot) ? _usedActionCounts[useSlot] + 1 : 1;
        var weaponUseOrdinal = spec.Kind == SimulatedActionKind.Gcd ? _weaponUseCount + 1 : 0;
        var appliedStatusCount = appliedStatuses.Count;
        Span<ulong> statusHosts = stackalloc ulong[_entityCount + 1];
        var newStatuses = 0;
        for (var index = 0; index < appliedStatusCount; index++)
        {
            var status = appliedStatuses[index];
            bool procAllowed;
            if (deferProcsToCastComplete)
            {
                // Casted actions roll procs once at CastComplete; precheck only guaranteed non-proc statuses at cast start.
                if (status.Proc != SimulatedProcKind.None || status.ProcPermille > 0)
                    continue;
                procAllowed = true;
            }
            else
            {
                procAllowed = ProcAllows(actionId, status, useOrdinal, weaponUseOrdinal);
                procAllowedOut[index] = procAllowed;
            }
            var hostCount = CopyActionStatusHosts(spec, status, statusTarget, statusHosts);
            for (var hostIndex = 0; hostIndex < hostCount; hostIndex++)
            {
                var statusHost = statusHosts[hostIndex];
                if (!ShouldApplyStatus(status, statusHost, procAllowed, gauge))
                    continue;
                if (IndexOfStatus(_statuses, _statusCount, statusHost, status.StatusId) < 0)
                    newStatuses++;
                if (!CanApplyStatus(statusHost, status) || _statusCount + newStatuses > _statuses.Length)
                {
                    failureReason = $"Status table is full; cannot apply {status.StatusId}";
                    return false;
                }
            }
        }

        failureReason = string.Empty;
        return true;
    }

    // Action settlement: instant runs on submit (t), casted runs on CastComplete (t + castMs).
    private void SettleActionEffects(uint actionId, in SimulatedActionSpec spec, ulong statusTarget,
        bool consumedInstantStatus, ReadOnlySpan<bool> preEvaluatedProcs = default,
        bool hasTargetLocation = false, Vector3 targetLocation = default)
    {
        var castGauge = CurrentGauge;
        var mpCost = ResourceCostOf(spec);
        var useOrdinal = StorageSlotOf(spec, out var useSlot) ? _usedActionCounts[useSlot] + 1 : 1;
        var weaponUseOrdinal = spec.Kind == SimulatedActionKind.Gcd ? _weaponUseCount + 1 : 0;
        var appliedStatuses = spec.AppliedStatuses;
        var appliedStatusCount = appliedStatuses?.Count ?? 0;
        Span<bool> procAllowed = appliedStatusCount <= ProcBitmapInline
            ? stackalloc bool[ProcBitmapInline] : new bool[appliedStatusCount];
        Span<ulong> statusHosts = stackalloc ulong[_entityCount + 1];
        if (appliedStatuses is not null)
        {
            if (preEvaluatedProcs.Length >= appliedStatusCount && appliedStatusCount > 0)
            {
                preEvaluatedProcs[..appliedStatusCount].CopyTo(procAllowed);
            }
            else
            {
                for (var index = 0; index < appliedStatusCount; index++)
                    procAllowed[index] = ProcAllows(actionId, appliedStatuses[index], useOrdinal, weaponUseOrdinal);
            }
        }

        if (consumedInstantStatus && spec.InstantCastStatus != 0)
            RemoveOwnedStatus(spec.InstantCastStatus);
        if (spec.DispelsTargetStatus)
            DispelTargetStatus(statusTarget);

        if (appliedStatuses is not null)
        {
            var projectedNew = 0;
            for (var index = 0; index < appliedStatusCount; index++)
            {
                var status = appliedStatuses[index];
                var hostCount = CopyActionStatusHosts(spec, status, statusTarget, statusHosts);
                for (var hostIndex = 0; hostIndex < hostCount; hostIndex++)
                {
                    var statusHost = statusHosts[hostIndex];
                    if (!ShouldApplyStatus(status, statusHost, procAllowed[index], castGauge))
                        continue;
                    var isNew = IndexOfStatus(_statuses, _statusCount, statusHost, status.StatusId) < 0;
                    if (isNew && _statusCount + projectedNew >= _statuses.Length)
                        continue;
                    if (isNew)
                        projectedNew++;
                    var allowDeadHost = (spec.RequiresDeadPartyMember || spec.RequiresDeadPlayer)
                        && status.Side != SimulatedStatusSide.Self;
                    ScheduleStatusLanding(statusHost, WithGaugeStacks(status, castGauge), allowDeadHost);
                }
            }
        }

        var potency = ApplyPositionalEvaluation(spec.ActionId, statusTarget, ResolvePotency(spec, castGauge));
        var hits = ResolveHits(spec, castGauge);
        var damageMultiplier = DamageMultiplierFor(statusTarget);
        var guaranteedHit = spec.GuaranteedCriticalDirectHit
            && (spec.GuaranteedCriticalDirectHitStatus == 0 || OwnsStatus(spec.GuaranteedCriticalDirectHitStatus));
        var guaranteedCrit = spec.GuaranteedCriticalHit
            || (spec.GuaranteedCriticalHitStatus != 0 && OwnsStatus(spec.GuaranteedCriticalHitStatus));
        if (!guaranteedHit && !guaranteedCrit && _simulationHooks is { } critHooks)
        {
            _hookActionTargetObjectId = statusTarget;
            try
            {
                guaranteedCrit = critHooks.IsGuaranteedCriticalHit(actionId, HookWorldView);
            }
            finally
            {
                _hookActionTargetObjectId = 0;
            }
        }

        var hitSnapshot = potency > 0 && hits > 0 ? CaptureDirectDamageSnapshot(guaranteedHit, guaranteedCrit) : default;

        // Capture pre-consumption condition masks for gauge effects and gauge rules before mutating live statuses.
        ulong gaugeEffectMask = 0;
        bool[]? extraGaugeEffectMask = null;
        if (spec.GaugeEffects is { } gaugeEffects)
        {
            if (gaugeEffects.Count > 64)
                extraGaugeEffectMask = new bool[gaugeEffects.Count - 64];
            for (var index = 0; index < gaugeEffects.Count; index++)
            {
                var effect = gaugeEffects[index];
                var met = effect.Condition is not { } condition || ConditionMet(condition, castGauge);
                if (!met)
                    continue;
                if (index < 64)
                    gaugeEffectMask |= 1UL << index;
                else
                    extraGaugeEffectMask![index - 64] = true;
            }
        }

        // Deduct MP and consume resources atomically at cast/use time so in-flight effects cannot double-spend.
        if (mpCost > 0)
            RestoreMp(-(long)mpCost);
        if (mpCost == 0 && spec.FreeResourceStatus != 0)
            RemoveOwnedStatus(spec.FreeResourceStatus);
        ConsumeStatuses(spec);
        if (spec.ConsumedStatusStack != 0)
            RemoveOwnedStatus(spec.ConsumedStatusStack, singleStack: true);
        if (spec.ReducedRecastActionId != 0 && TryFindSpec(spec.ReducedRecastActionId, out var reduced))
            AdvanceRecastGroup(RecastGroupOf(reduced), spec.RecastReductionMs);

        if (EffectLandDelayMs <= 0)
        {
            ApplySettledActionEffects(
                actionId,
                in spec,
                statusTarget,
                potency,
                hits,
                damageMultiplier,
                in hitSnapshot,
                gaugeEffectMask,
                extraGaugeEffectMask);
        }
        else
        {
            ScheduleActionEffectLanding(
                actionId,
                in spec,
                statusTarget,
                potency,
                hits,
                damageMultiplier,
                in hitSnapshot,
                gaugeEffectMask,
                extraGaugeEffectMask);
        }

        RecordActionUsed(actionId, spec, statusTarget, hasTargetLocation, targetLocation);
        if (spec.Kind == SimulatedActionKind.Gcd)
            _weaponUseCount++;
        ActionRequests++;
        if (spec.Kind == SimulatedActionKind.Gcd && InRecoveryWindow(_clock.ElapsedMs))
            PostResurrectionGcds++;
        LastActionId = actionId;
        LastSuccessfulActionId = actionId;
        LastFailureActionId = 0;
        LastFailureReason = null;
    }

    private void ApplySettledActionEffects(
        uint actionId,
        in SimulatedActionSpec spec,
        ulong statusTarget,
        float potency,
        int hits,
        float damageMultiplier,
        in DirectDamageSnapshot hitSnapshot,
        ulong gaugeEffectMask,
        bool[]? extraGaugeEffectMask)
    {
        if (spec.RestoreMpPercent > 0)
            RestoreMp((long)_player.MaxMp * spec.RestoreMpPercent / 100);

        if (spec.GaugeEffects is { } gaugeEffects)
        {
            for (var index = 0; index < gaugeEffects.Count; index++)
            {
                var shouldApply = index < 64
                    ? (gaugeEffectMask & (1UL << index)) != 0
                    : extraGaugeEffectMask is not null && extraGaugeEffectMask[index - 64];
                if (shouldApply)
                    ApplyGaugeEffect(gaugeEffects[index]);
            }
        }

        // Evaluate gauge accumulation rules after this action's own GaugeEffects update CurrentGauge (e.g. the GCD that starts a song also accumulates).
        for (var index = 0; index < _gaugeRuleCount; index++)
        {
            var rule = _gaugeRules[index];
            if (rule.TriggerKind == spec.Kind && ConditionMet(rule.Condition, CurrentGauge))
                ApplyGaugeEffect(rule.Effect);
        }

        _lastActionDealtCriticalHit = false;
        if (!spec.AoeFromSelf)
            for (var hit = 0; hit < hits; hit++)
                DealDirectDamage(actionId, potency, damageMultiplier, statusTarget, in hitSnapshot);
        if (spec.AoeRadiusYalms > 0f)
            DealAoeSplash(actionId, potency, hits, statusTarget, spec, in hitSnapshot);

        var matchedCombo = spec.ComboFromActionId != 0 && IsComboAfter(spec.ComboFromActionId);
        _lastActionMatchedCombo = matchedCombo;
        if (spec.BreaksCombo
            || (spec.ComboFromActionId != 0 && (spec.ComboDurationMs <= 0 || !matchedCombo)))
        {
            _comboActionId = 0;
            _comboExpiresAtMs = 0;
        }
        else if (spec.ComboDurationMs > 0)
        {
            _comboActionId = actionId;
            _comboExpiresAtMs = _clock.ElapsedMs + spec.ComboDurationMs;
        }

        if (_simulationHooks is { } hooks)
        {
            _hookActionTargetObjectId = statusTarget;
            try
            {
                hooks.ApplyAfterAction(actionId, HookWorldView, HookWorldMutator);
            }
            finally
            {
                _hookActionTargetObjectId = 0;
            }
        }

        EmitFrameEvent(CombatEventKind.ActionEffect, _player.ObjectId, actionId, statusTarget);
    }
}
