using System.Numerics;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.Log;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Modules;

namespace AEAssist4.Mechanics;

/// <summary>单线程宿主机制执行协调器状态机阶段。</summary>
public enum MechanicsActuationState : byte
{
    /// <summary>空闲（无活跃非平面过渡动作或纯辅助模式）。</summary>
    Idle = 0,
    /// <summary>正走近触发区（弹跳垫/传送门/交互物件/状态区域）。</summary>
    Approaching = 1,
    /// <summary>已就位，等待触发时间窗或就绪门控开放。</summary>
    WaitingWindow = 2,
    /// <summary>动作已提交，等待服务器语义确认（带防延迟双切锁）。</summary>
    InFlightPending = 3,
    /// <summary>处于弹跳滞空或传送跨区锁定期。</summary>
    InTransitLockout = 4,
    /// <summary>动作确认后冷却抑制期（防止旧求解纪元二次触发或弹回返程垫）。</summary>
    CooldownSuppress = 5
}

/// <summary>驱动 <see cref="MechanicsActuationCoordinator"/> 的单帧只读输入快照（零堆分配）。</summary>
public readonly struct MechanicsActuationFrameInput
{
    /// <summary>当前单调时间戳（毫秒）。</summary>
    public long NowMs { get; init; }
    /// <summary>当前逻辑时刻（秒）。</summary>
    public float NowSec { get; init; }
    /// <summary>估算网络往返延迟 RTT（毫秒）。</summary>
    public float EstimatedRttMs { get; init; }
    /// <summary>玩家 3D 世界坐标。</summary>
    public Vector3 PlayerPos3D { get; init; }
    /// <summary>玩家实体 ObjectId。</summary>
    public ulong PlayerObjectId { get; init; }
    /// <summary>当前硬目标实体 ObjectId（无目标为 null 或 0）。</summary>
    public ulong? CurrentTargetObjectId { get; init; }
    /// <summary>当前硬目标数据 ID（无目标为 0）。</summary>
    public uint CurrentTargetDataId { get; init; }
    /// <summary>玩家是否正在咏唱读条。</summary>
    public bool IsPlayerCasting { get; init; }
    /// <summary>全局停手/动作抑制状态。</summary>
    public bool IsActionsSuppressed { get; init; }
    /// <summary>即将生效的特殊机制模式（热病/冻结/禁移动等）。</summary>
    public WorldSpecialMode ImminentSpecialMode { get; init; }
    /// <summary>是否允许自动控制移动（WalkInZone / JumpPad / Portal / 靠近交互物）。</summary>
    public bool ControlMovement { get; init; }
    /// <summary>是否允许战斗中自动交互场景物体/NPC。</summary>
    public bool AutoInteractInCombat { get; init; }
    /// <summary>是否允许自动触发机制副本特殊技能。</summary>
    public bool AutoUseMechanicDutyActions { get; init; }
    /// <summary>当前是否处于用户手动移动覆写态（命中时立即中止自动执行）。</summary>
    public bool IsUserManualOverride { get; init; }
    /// <summary>当前是否处于跳板滞空/跨区转场安全锁。</summary>
    public bool IsInTransitLockout { get; init; }
    /// <summary>最近一次滞空/转场落地稳定完成时刻（毫秒）。</summary>
    public long LastTransitLandedAtMs { get; init; }
    /// <summary>当前可执行阶段是否包含非平面过渡动作。</summary>
    public bool HasActiveTransition { get; init; }
    /// <summary>当前活跃非平面过渡动作轨迹段。</summary>
    public TrajectorySegment ActiveTransitionSegment { get; init; }
    /// <summary>玩家当前非平面遍历与特殊技能状态快照。</summary>
    public TraversalStateSnapshot TraversalState { get; init; }
    /// <summary>当前剩余公共冷却（毫秒）。</summary>
    public float GcdRemainingMs { get; init; }
}

/// <summary>单帧机制执行协调器输出（零堆分配）。</summary>
public readonly struct MechanicsActuationOutput
{
    /// <summary>当前状态机阶段。</summary>
    public MechanicsActuationState State { get; init; }
    /// <summary>是否需要停步以完成读条特殊技能或原地交互。</summary>
    public bool RequestStopMove { get; init; }
    /// <summary>是否需要暂停普通技能读条以准备带咏唱的机制特殊技能。</summary>
    public bool RequestHoldCasts { get; init; }
    /// <summary>处于冷却抑制期的交互物 ID（0 表示无）。</summary>
    public uint SuppressedAffordanceId { get; init; }
    /// <summary>是否产出待调度的副本特殊技能预约请求。</summary>
    public bool HasPendingDutyAction { get; init; }
    /// <summary>待调度的副本特殊技能预约请求。</summary>
    public MechanicActionScheduleRequest DutyActionRequest { get; init; }
    /// <summary>本帧是否实际发起了一次场景交互。</summary>
    public bool DidInteractThisFrame { get; init; }
    /// <summary>本帧是否静默恢复了交互前的战斗目标。</summary>
    public bool DidRestoreTargetThisFrame { get; init; }
}

/// <summary>
/// 单线程宿主非平面机制执行协调器（严格零堆分配）。
/// 统一编排走入状态区（<c>StateZone</c>）、战斗内目标保护交互（<c>Interact</c>）、
/// 三层防延迟双切锁副本特殊技能（<c>DutyAction</c>）及弹跳/传送防回弹抑制（<c>JumpPad</c>/<c>Portal</c>）。
/// 当全部自动执行开关关闭时严格运行于干跑只读顾问模式，不发起任何移动、交互、目标切换或技能提交。
/// </summary>
public sealed class MechanicsActuationCoordinator : IMobilityScheduleSource
{
    /// <summary>向战斗调度器提交副本特殊技能预约时使用的来源标识。</summary>
    public const string ScheduleSource = "mechanic-duty-action";

    /// <summary>战斗内交互暂缓自动选敌的最大硬性上限（毫秒）。</summary>
    public const long MaxAutoTargetSuspendTtlMs = 450L;

    /// <summary>在途锁最小时长（毫秒）。</summary>
    public const long MinInFlightLockMs = 450L;

    /// <summary>在途锁最大时长（毫秒）。</summary>
    public const long MaxInFlightLockMs = 900L;

    /// <summary>状态语义确认后的最小冷却滞回时长（毫秒，确保旧求解纪元不会把状态切回）。</summary>
    public const long PostConfirmHysteresisMs = 600L;

    /// <summary>弹跳/传送落地后的防回弹抑制时长（毫秒）。</summary>
    public const long PostTransitSuppressMs = 1_200L;

    /// <summary>未确认超时后的最大有界重试次数。</summary>
    public const int MaxUnconfirmedRetries = 3;

    private const float DefaultInteractReachYalms = 3.5f;
    private const float InteractSearchPaddingYalms = 4.0f;
    private const float DefaultTriggerRadiusYalms = 1.5f;

    private readonly IMemApiWorldInteraction? _worldInteraction;
    private readonly IMemApiTarget? _targets;
    private readonly ICombatFrameTargetSelector? _targetSelector;
    private readonly ICombatFrameSnapshotSource? _snapshotSource;
    private readonly IMemApiAction? _actions;

    private MechanicsActuationState _state = MechanicsActuationState.Idle;
    private bool _autoTargetSuspended;
    private long _autoTargetSuspendUntilMs;
    private bool _awaitingTargetRestore;
    private ulong _savedTargetObjectId;
    private uint _savedTargetDataId;
    private ulong _interactedEntityId;

    // 3 层在途防双切锁（DutyAction 与 Interact 共用单线程零分配结构）。
    private bool _inFlightActive;
    private bool _inFlightIsDutyAction;
    private uint _inFlightAffordanceId;
    private uint _inFlightActionId;
    private ulong _inFlightEntityId;
    private long _inFlightSubmittedAtMs;
    private long _inFlightLockUntilMs;
    private bool _inFlightHasPreActionSeq;
    private ushort _inFlightPreActionSeq;
    private byte _inFlightPreCharges;
    private TraversalStateMask _inFlightPreStateMask;
    private StateExpiryBuffer8 _inFlightPreStateExpiry;
    private TraversalStateMask _inFlightExpectedStateAfter;
    private AffordanceStateOp _inFlightStateOp;
    private byte _inFlightDutySlot;
    private int _retryCount;

    // 确认后冷却抑制与防回弹记录。
    private uint _suppressedAffordanceId;
    private uint _suppressedActionId;
    private long _cooldownSuppressUntilMs;
    private uint _lastTransitAffordanceId;
    private long _observedTransitLandedAtMs;

    // 供宿主 CombatRoutineService 同帧消费的零分配待调度槽位。
    private bool _hasPendingDutyAction;
    private MechanicActionScheduleRequest _pendingDutyActionRequest;
    private bool _shouldCancelPendingDutyAction;

    // 供 CombatScheduler 同帧消费的零分配主动离散位移预约槽位。
    private bool _hasPendingMobility;
    private MobilityScheduleRequest _pendingMobilityRequest;
    private bool _shouldCancelPendingMobility;
    private uint _lastConfirmedMobilityActionId;
    private long _lastConfirmedMobilityAtMs = long.MinValue;
    private AttemptId _lastConfirmedMobilityAttempt;
    private bool _hasLastConfirmedMobilityAttempt;
    private readonly DisplacementAttributionTracker _displacement = new();
    private bool _pendingMobilityHasExpectation;
    private uint _pendingMobilityActionId;
    private Vector2 _pendingMobilityOriginXZ;
    private Vector2 _pendingMobilityExpectedLandingXZ;
    private bool _pendingMobilityIsBlink;
    private long _pendingMobilityExpiryMs;
    private long _pendingMobilitySession;
    private int _pendingMobilityGeneration;
    private int _mobilityGeneration;

    // 暂存本帧挂起提交的语义元数据与提交前动作序号，供 ConfirmDutyActionSubmitted 立即上锁。
    private TrajectoryActionMeta _pendingSubmitMeta;
    private TraversalStateSnapshot _pendingSubmitState;
    private float _pendingSubmitRttMs;
    private bool _pendingSubmitHasActionSeq;
    private ushort _pendingSubmitActionSeq;
    private bool _hasPendingSubmitSnapshot;

    /// <summary>构造单线程机制执行协调器。</summary>
    public MechanicsActuationCoordinator(
        IMemApiWorldInteraction? worldInteraction = null,
        IMemApiTarget? targets = null,
        ICombatFrameTargetSelector? targetSelector = null,
        ICombatFrameSnapshotSource? snapshotSource = null,
        IMemApiAction? actions = null)
    {
        _worldInteraction = worldInteraction;
        _targets = targets;
        _targetSelector = targetSelector;
        _snapshotSource = snapshotSource;
        _actions = actions;
    }

    /// <summary>当前状态机阶段。</summary>
    public MechanicsActuationState State => _state;

    /// <summary>当前是否处于 3 层在途防双切锁激活态。</summary>
    public bool IsInFlightLockActive => _inFlightActive;

    /// <summary>当前在途锁锁定截止时间戳（毫秒）。</summary>
    public long InFlightLockUntilMs => _inFlightLockUntilMs;

    /// <summary>当前是否处于外部自动选敌暂缓期。</summary>
    public bool IsAutoTargetSuspended => _autoTargetSuspended;

    /// <summary>当前挂起的机制副本特殊技能预约请求（供 <c>CombatRoutineService</c> 消费）。</summary>
    public MechanicActionScheduleRequest? PendingDutyActionRequest =>
        _hasPendingDutyAction ? _pendingDutyActionRequest : null;

    /// <summary>本帧是否要求撤销战斗调度器中旧的机制副本特殊技能预约。</summary>
    public bool ShouldCancelPendingDutyAction => _shouldCancelPendingDutyAction;

    /// <summary>当前挂起的机制主动离散位移预约请求（供 <see cref="CombatScheduler"/> 消费）。</summary>
    public MobilityScheduleRequest? PendingMobilityRequest =>
        _hasPendingMobility ? _pendingMobilityRequest : null;

    /// <summary>本帧是否要求撤销战斗调度器中旧的机制主动离散位移预约。</summary>
    public bool ShouldCancelPendingMobility => _shouldCancelPendingMobility;

    /// <summary>最近一次已由调度器确认提交的离散位移技能 ID。</summary>
    public uint LastConfirmedMobilityActionId => _lastConfirmedMobilityActionId;

    /// <summary>最近一次已由调度器确认提交离散位移的单调时间戳（毫秒）。</summary>
    public long LastConfirmedMobilityAtMs => _lastConfirmedMobilityAtMs;

    /// <summary>最近一次位移归属观测结果（仅落点匹配且安全时 <see cref="LastDisplacementReanchorAllowed"/> 为真）。</summary>
    public DisplacementAttributionOutcome LastDisplacementOutcome => _displacement.LastOutcome;
    /// <summary>当前是否允许按实测位置重锚。</summary>
    public bool LastDisplacementReanchorAllowed => _displacement.ReanchorAllowed;
    /// <summary>允许重锚时使用的实测位置 XZ。</summary>
    public Vector2 LastDisplacementReanchorPositionXZ => _displacement.ReanchorPositionXZ;
    /// <summary>当前位移归属阶段。</summary>
    public DisplacementAttributionPhase DisplacementPhase => _displacement.Phase;
    /// <summary>是否仍跟踪在途位移预期（到期/清除后为 false；账本终态由调度器独立维护）。</summary>
    public bool HasDisplacementExpectation => _displacement.HasExpectation;
    /// <summary>当前求解代次（复位递增；用于位移归属换代替换预期）。</summary>
    public int MobilityGeneration => _mobilityGeneration;

    /// <summary>发布本帧待调度的机制主动离散位移预约请求（零堆分配）。</summary>
    internal void PublishPendingMobility(in MobilityScheduleRequest request)
    {
        _hasPendingMobility = true;
        _pendingMobilityRequest = request;
        _shouldCancelPendingMobility = false;
        _pendingMobilityHasExpectation = false;
    }

    /// <summary>发布本帧待调度的机制主动离散位移预约请求，并登记起源/预期落点/到期，供受理后建立位移归属预期。</summary>
    internal void PublishPendingMobility(
        in MobilityScheduleRequest request,
        Vector2 originXZ,
        Vector2 expectedLandingXZ,
        bool isBlink,
        long expiryMs,
        long session)
    {
        PublishPendingMobility(in request);
        _pendingMobilityHasExpectation = true;
        _pendingMobilityActionId = request.ActionId;
        _pendingMobilityOriginXZ = originXZ;
        _pendingMobilityExpectedLandingXZ = expectedLandingXZ;
        _pendingMobilityIsBlink = isBlink;
        _pendingMobilityExpiryMs = expiryMs;
        _pendingMobilitySession = session;
        _pendingMobilityGeneration = _mobilityGeneration;
    }

    /// <summary>请求撤销战斗调度器中旧的机制主动离散位移预约。</summary>
    internal void RequestCancelPendingMobility()
    {
        _hasPendingMobility = false;
        _pendingMobilityRequest = default;
        _shouldCancelPendingMobility = true;
        _pendingMobilityHasExpectation = false;
    }

    /// <summary>清除当前帧离散位移撤销标记（无变化帧保持静默）。</summary>
    internal void ClearMobilityBridgeFlags()
    {
        _hasPendingMobility = false;
        _pendingMobilityRequest = default;
        _shouldCancelPendingMobility = false;
        _pendingMobilityHasExpectation = false;
    }

    /// <inheritdoc />
    public void ConfirmMobilityActionSubmitted(uint actionId, long nowMs, AttemptId attempt)
    {
        if (actionId == 0u)
            return;

        DisplacementExpectation? expectation = null;
        if (_pendingMobilityHasExpectation && _pendingMobilityActionId == actionId)
        {
            expectation = new DisplacementExpectation
            {
                Attempt = attempt,
                SubmittedAtMs = nowMs,
                Session = _pendingMobilitySession,
                Generation = _pendingMobilityGeneration,
                ActualId = actionId,
                TargetObjectId = _pendingMobilityRequest.TargetObjectId,
                OriginXZ = _pendingMobilityOriginXZ,
                ExpectedLandingXZ = _pendingMobilityExpectedLandingXZ,
                ExpectedRadiusYalms = DisplacementAttributionTracker.DefaultLandingRadiusYalms,
                ExpiryMs = _pendingMobilityExpiryMs,
                IsBlink = _pendingMobilityIsBlink
            };
        }
        ClearMobilityBridgeFlags();
        _lastConfirmedMobilityActionId = actionId;
        _lastConfirmedMobilityAtMs = nowMs;
        _lastConfirmedMobilityAttempt = attempt;
        _hasLastConfirmedMobilityAttempt = true;
        if (expectation is not { } actual)
        {
            _displacement.Reset();
            return;
        }
        TrackDisplacement(in actual);
    }

    void IMobilityScheduleSource.ConfirmUnscheduledMovement(in ActionAttempt attempt, long session, Vector2 origin, Vector2 landing, bool isBlink)
        => TrackDisplacement(new DisplacementExpectation
        {
            Attempt = attempt.Id,
            SubmittedAtMs = attempt.SubmittedAtMs,
            Session = session,
            Generation = _mobilityGeneration,
            ActualId = attempt.ActualId,
            TargetObjectId = attempt.TargetObjectId ?? 0,
            OriginXZ = origin,
            ExpectedLandingXZ = landing,
            ExpectedRadiusYalms = DisplacementAttributionTracker.DefaultLandingRadiusYalms,
            ExpiryMs = attempt.DeadlineMs,
            IsFireAndForget = attempt.ConfirmPolicy == ConfirmPolicy.FireAndForget,
            IsBlink = isBlink
        });

    private void TrackDisplacement(in DisplacementExpectation expectation)
    {
        _displacement.Begin(in expectation);
        _displacement.ObserveReceipt(expectation.Attempt, expectation.SubmittedAtMs);
    }

    // The planner samples before scheduler settlement. A same-frame rejection must veto the landing.
    internal void ObservePendingMovementFailure(in CombatFrame frame)
    {
        if (!_displacement.HasExpectation)
            return;

        var expected = _displacement.ActiveExpectation;
        foreach (ref readonly var evt in frame.Events.Events.Span)
        {
            if (evt.ActorObjectId != frame.Player.ObjectId || evt.ActionId != expected.ActualId
                || evt.ObservedAtMs < expected.SubmittedAtMs)
                continue;

            // A self-centered action can report its first hit as the effect target.
            if (expected.TargetObjectId != 0 && evt.TargetObjectId is > 0 and var target
                && target != expected.TargetObjectId
                && !(evt.Kind == CombatEventKind.ActionEffect && expected.TargetObjectId == evt.ActorObjectId))
                continue;

            if (evt.Kind == CombatEventKind.CastCancelled)
                _displacement.ObserveCancelled(expected.Attempt);
            else if (ActionConfirmationRules.IsRejection(in evt))
                _displacement.ObserveRejected(expected.Attempt);
            else
                continue;
            return;
        }
    }

    /// <summary>Only the matching attempt can release a scheduled mobility lock.</summary>
    public void NotifyMobilityAttemptTerminal(AttemptId attempt, ActionAttemptState state, long nowMs)
    {
        if (state == ActionAttemptState.Confirmed)
        {
            if (_displacement.HasExpectation && _displacement.ActiveExpectation.Attempt == attempt)
                _displacement.ObserveReceipt(attempt, nowMs);
            return;
        }
        if (state is not (ActionAttemptState.Rejected or ActionAttemptState.TimedOut or ActionAttemptState.Cancelled))
            return;

        _ = state switch
        {
            ActionAttemptState.Rejected => _displacement.ObserveRejected(attempt),
            ActionAttemptState.TimedOut => _displacement.ObserveTimedOut(attempt),
            ActionAttemptState.Cancelled => _displacement.ObserveCancelled(attempt),
            _ => DisplacementAttributionOutcome.None
        };

        if (_hasLastConfirmedMobilityAttempt && _lastConfirmedMobilityAttempt == attempt)
        {
            _lastConfirmedMobilityActionId = 0u;
            _lastConfirmedMobilityAtMs = long.MinValue;
            _lastConfirmedMobilityAttempt = default;
            _hasLastConfirmedMobilityAttempt = false;
        }
    }

    /// <summary>
    /// 逐帧观测实测位置并更新位移归属：只有动作受理后的实际坐标进入匹配且安全的落点才允许重锚；
    /// 击退重叠、跨坑/不可行走、落点不符、换代或过期均清除预期（不按预期点提前重锚）。
    /// </summary>
    public DisplacementAttributionOutcome ObserveDisplacement(
        long nowMs,
        long session,
        int generation,
        Vector2 actualXZ,
        bool pointWalkable,
        bool landingSafe,
        bool knockbackOverlap,
        bool sampleIsLanding = true)
    {
        var context = _displacement.ObserveContext(session, generation);
        if (context is DisplacementAttributionOutcome.SessionChanged or DisplacementAttributionOutcome.GenerationChanged)
            return context;
        if (knockbackOverlap)
            return _displacement.ObserveKnockback(nowMs);
        return _displacement.ObservePosition(actualXZ, nowMs, pointWalkable, landingSafe, sampleIsLanding);
    }

    /// <summary>当前受冷却抑制的交互物 ID（0 表示无）。</summary>
    public uint SuppressedAffordanceId => _suppressedAffordanceId;

    /// <summary>当帧累计未确认重试次数。</summary>
    public int RetryCount => _retryCount;

    /// <summary>重置全部运行态并无条件释放自动选敌暂缓（切区/脱战/禁用时调用）。</summary>
    public void Reset()
    {
        ReleaseAutoTargetSuspend();
        _awaitingTargetRestore = false;
        _savedTargetObjectId = 0UL;
        _savedTargetDataId = 0u;
        _interactedEntityId = 0UL;
        ClearInFlightLock();
        _retryCount = 0;
        _suppressedAffordanceId = 0u;
        _suppressedActionId = 0u;
        _cooldownSuppressUntilMs = 0L;
        _lastTransitAffordanceId = 0u;
        _hasPendingDutyAction = false;
        _pendingDutyActionRequest = default;
        _shouldCancelPendingDutyAction = true;
        _hasPendingMobility = false;
        _pendingMobilityRequest = default;
        _shouldCancelPendingMobility = true;
        _lastConfirmedMobilityActionId = 0u;
        _lastConfirmedMobilityAtMs = long.MinValue;
        _lastConfirmedMobilityAttempt = default;
        _hasLastConfirmedMobilityAttempt = false;
        _displacement.Reset();
        _pendingMobilityHasExpectation = false;
        _mobilityGeneration++;
        _pendingSubmitHasActionSeq = false;
        _pendingSubmitActionSeq = 0;
        _pendingSubmitMeta = default;
        _pendingSubmitState = default;
        _pendingSubmitRttMs = 0f;
        _hasPendingSubmitSnapshot = false;
        _state = MechanicsActuationState.Idle;
    }

    /// <summary>
    /// 在战斗调度器或暂停直通路径成功提交副本特殊技能的当帧立即调用，
    /// 锁入第 1 层在途防双切闩锁（<c>LockUntilMs = nowMs + clamp(2*RTT + 250ms, 450ms, 900ms)</c>）。
    /// 使用提交前通过无副作用 <see cref="IMemApiAction.ReadActionQueue"/> 捕获的动作序号，避免与主事件管线争抢 <c>ReadActionSequence</c>。
    /// </summary>
    public void ConfirmDutyActionSubmitted(uint actionId, long nowMs)
    {
        if (actionId == 0u || !_hasPendingSubmitSnapshot)
            return;

        if (_pendingSubmitMeta.DutyActionId != 0u && _pendingSubmitMeta.DutyActionId != actionId)
            return;

        var meta = _pendingSubmitMeta;
        var pendingState = _pendingSubmitState;
        var rttMs = _pendingSubmitRttMs;
        var hasActionSeq = _pendingSubmitHasActionSeq;
        var actionSeq = _pendingSubmitActionSeq;

        _pendingSubmitMeta = default;
        _pendingSubmitState = default;
        _pendingSubmitRttMs = 0f;
        _pendingSubmitHasActionSeq = false;
        _pendingSubmitActionSeq = 0;
        _hasPendingSubmitSnapshot = false;

        var slot = pendingState.GetDutyAction(meta.DutyActionSlot);
        var lockMs = ComputeInFlightLockDurationMs(rttMs);

        _inFlightActive = true;
        _inFlightIsDutyAction = true;
        _inFlightAffordanceId = meta.AffordanceId;
        _inFlightActionId = actionId;
        _inFlightEntityId = 0UL;
        _inFlightSubmittedAtMs = nowMs;
        _inFlightLockUntilMs = checked(nowMs + lockMs);
        _inFlightHasPreActionSeq = hasActionSeq;
        _inFlightPreActionSeq = actionSeq;
        _inFlightPreCharges = slot.CurrentCharges;
        _inFlightPreStateMask = pendingState.ActiveMask;
        _inFlightPreStateExpiry = pendingState.StateExpiryBuffer;
        _inFlightExpectedStateAfter = meta.ExpectedStateAfter;
        _inFlightStateOp = meta.StateOp;
        _inFlightDutySlot = meta.DutyActionSlot;

        _hasPendingDutyAction = false;
        _pendingDutyActionRequest = default;
        _shouldCancelPendingDutyAction = false;
        _state = MechanicsActuationState.InFlightPending;
    }

    /// <summary>计算 3 层防双切锁的第 1 层在途锁时长（毫秒）：<c>clamp(2 * RTT + 250, 450, 900)</c>。</summary>
    public static long ComputeInFlightLockDurationMs(float estimatedRttMs)
    {
        var safeRtt = float.IsFinite(estimatedRttMs) && estimatedRttMs > 0f ? estimatedRttMs : 80f;
        var raw = (long)MathF.Ceiling((2f * safeRtt) + 250f);
        return Math.Clamp(raw, MinInFlightLockMs, MaxInFlightLockMs);
    }

    /// <summary>执行单帧机制状态机评估与安全执行（严格零堆分配）。</summary>
    public MechanicsActuationOutput Update(in MechanicsActuationFrameInput input)
    {
        _hasPendingDutyAction = false;
        _pendingDutyActionRequest = default;
        _shouldCancelPendingDutyAction = false;

        var didInteract = false;
        var didRestoreTarget = false;
        var requestStopMove = false;
        var requestHoldCasts = false;

        // 0. 始终先执行战斗交互后的静默目标恢复与有界 TTL 到期清理（即便状态机空闲或用户接管也不泄漏挂起）。
        if (_awaitingTargetRestore)
            didRestoreTarget = TryProcessTargetRestore(in input);

        if (_autoTargetSuspended && input.NowMs >= _autoTargetSuspendUntilMs)
            ReleaseAutoTargetSuspend();

        // 1. 观测滞空/跨区落地完成事件：置入防回弹冷却抑制。
        if (input.LastTransitLandedAtMs > _observedTransitLandedAtMs)
        {
            _observedTransitLandedAtMs = input.LastTransitLandedAtMs;
            if (_lastTransitAffordanceId != 0u)
            {
                EnterCooldownSuppress(_lastTransitAffordanceId, 0u, checked(input.NowMs + PostTransitSuppressMs));
                _lastTransitAffordanceId = 0u;
            }
            else if (_state == MechanicsActuationState.InTransitLockout)
            {
                _state = MechanicsActuationState.Idle;
            }
        }

        // 2. 冷却抑制过期检查。
        if (_state == MechanicsActuationState.CooldownSuppress && input.NowMs >= _cooldownSuppressUntilMs)
        {
            _suppressedAffordanceId = 0u;
            _suppressedActionId = 0u;
            _state = MechanicsActuationState.Idle;
        }

        // 3. 在途防双切锁（第 2/3 层）无论用户是否移动均持续监测，防止丢失确认窗口。
        if (_inFlightActive)
        {
            UpdateInFlightPending(in input);
            return new MechanicsActuationOutput
            {
                State = _state,
                SuppressedAffordanceId = _suppressedAffordanceId,
                DidRestoreTargetThisFrame = didRestoreTarget
            };
        }

        // 4. 用户手动移动覆写：立即中止所有自动接近/交互/预约（绝不与玩家争抢控制权）。
        if (input.IsUserManualOverride)
        {
            ReleaseAutoTargetSuspend();
            _shouldCancelPendingDutyAction = true;
            if (_state != MechanicsActuationState.CooldownSuppress)
                _state = MechanicsActuationState.Idle;

            return new MechanicsActuationOutput
            {
                State = _state,
                SuppressedAffordanceId = _suppressedAffordanceId,
                DidRestoreTargetThisFrame = didRestoreTarget
            };
        }

        // 5. 滞空/跨区安全锁：挂起全部自动执行并记录起跳交互物 ID 供落地后防回弹抑制。
        if (input.IsInTransitLockout)
        {
            if (input.HasActiveTransition
                && input.ActiveTransitionSegment.MoveMode is TrajectoryMoveMode.JumpPad or TrajectoryMoveMode.Portal
                && input.ActiveTransitionSegment.ActionMeta.AffordanceId != 0u)
            {
                _lastTransitAffordanceId = input.ActiveTransitionSegment.ActionMeta.AffordanceId;
            }

            _shouldCancelPendingDutyAction = true;
            _state = MechanicsActuationState.InTransitLockout;
            return new MechanicsActuationOutput
            {
                State = _state,
                SuppressedAffordanceId = _suppressedAffordanceId,
                DidRestoreTargetThisFrame = didRestoreTarget
            };
        }

        if (_state == MechanicsActuationState.InTransitLockout)
            _state = MechanicsActuationState.Idle;

        // 6. 无活跃非平面过渡段：保持空闲或冷却抑制。
        if (!input.HasActiveTransition || !input.ActiveTransitionSegment.IsTransitionAction)
        {
            _shouldCancelPendingDutyAction = true;
            if (_state != MechanicsActuationState.CooldownSuppress)
                _state = MechanicsActuationState.Idle;

            return new MechanicsActuationOutput
            {
                State = _state,
                SuppressedAffordanceId = _suppressedAffordanceId,
                DidRestoreTargetThisFrame = didRestoreTarget
            };
        }

        var seg = input.ActiveTransitionSegment;
        var meta = seg.ActionMeta;

        // 若该交互物或同一特殊技能仍在确认后冷却抑制期内，严格静默不二次触发。
        if (IsSuppressed(meta.AffordanceId, meta.DutyActionId, input.NowMs))
        {
            _shouldCancelPendingDutyAction = true;
            _state = MechanicsActuationState.CooldownSuppress;
            return new MechanicsActuationOutput
            {
                State = _state,
                SuppressedAffordanceId = _suppressedAffordanceId,
                DidRestoreTargetThisFrame = didRestoreTarget
            };
        }

        switch (seg.MoveMode)
        {
            case TrajectoryMoveMode.StateZone:
                EvaluateStateZone(in input, in seg, in meta);
                break;

            case TrajectoryMoveMode.JumpPad:
            case TrajectoryMoveMode.Portal:
                EvaluateJumpOrPortal(in input, in seg, in meta);
                break;

            case TrajectoryMoveMode.Interact:
                EvaluateInteract(in input, in seg, in meta, out didInteract, out requestStopMove);
                break;

            case TrajectoryMoveMode.DutyAction:
                EvaluateDutyAction(in input, in seg, in meta, out requestStopMove, out requestHoldCasts);
                break;

            default:
                _state = MechanicsActuationState.Idle;
                break;
        }

        return new MechanicsActuationOutput
        {
            State = _state,
            RequestStopMove = requestStopMove,
            RequestHoldCasts = requestHoldCasts,
            SuppressedAffordanceId = _suppressedAffordanceId,
            HasPendingDutyAction = _hasPendingDutyAction,
            DutyActionRequest = _pendingDutyActionRequest,
            DidInteractThisFrame = didInteract,
            DidRestoreTargetThisFrame = didRestoreTarget
        };
    }

    private void EvaluateStateZone(
        in MechanicsActuationFrameInput input,
        in TrajectorySegment seg,
        in TrajectoryActionMeta meta)
    {
        if (!input.ControlMovement)
        {
            _state = MechanicsActuationState.Idle;
            return;
        }

        var traversal = input.TraversalState;
        if (meta.StateOp != AffordanceStateOp.None
            && IsStateOutcomeSatisfied(in traversal, meta.ExpectedStateAfter, meta.StateOp, ResolveRequiredUntilSec(in seg, input.NowSec)))
        {
            EnterCooldownSuppress(meta.AffordanceId, 0u, checked(input.NowMs + PostConfirmHysteresisMs));
            return;
        }

        var triggerRadius = meta.TriggerRadiusYalms > 0.1f ? meta.TriggerRadiusYalms : DefaultTriggerRadiusYalms;
        var playerXZ = new Vector2(input.PlayerPos3D.X, input.PlayerPos3D.Z);
        var dist = Vector2.Distance(playerXZ, seg.StartXZ);
        _state = dist > triggerRadius
            ? MechanicsActuationState.Approaching
            : MechanicsActuationState.WaitingWindow;
    }

    private void EvaluateJumpOrPortal(
        in MechanicsActuationFrameInput input,
        in TrajectorySegment seg,
        in TrajectoryActionMeta meta)
    {
        if (!input.ControlMovement)
        {
            _state = MechanicsActuationState.Idle;
            return;
        }

        if (meta.AffordanceId != 0u)
            _lastTransitAffordanceId = meta.AffordanceId;

        var triggerRadius = meta.TriggerRadiusYalms > 0.1f ? meta.TriggerRadiusYalms : DefaultTriggerRadiusYalms;
        var playerXZ = new Vector2(input.PlayerPos3D.X, input.PlayerPos3D.Z);
        var dist = Vector2.Distance(playerXZ, seg.StartXZ);
        _state = dist > triggerRadius
            ? MechanicsActuationState.Approaching
            : MechanicsActuationState.WaitingWindow;
    }

    private void EvaluateInteract(
        in MechanicsActuationFrameInput input,
        in TrajectorySegment seg,
        in TrajectoryActionMeta meta,
        out bool didInteract,
        out bool requestStopMove)
    {
        didInteract = false;
        requestStopMove = false;

        // 纯辅助模式：未开启 AutoInteractInCombat 时绝不发起 TryInteract 或暂缓选敌。
        if (!input.AutoInteractInCombat)
        {
            _state = input.ControlMovement ? MechanicsActuationState.Approaching : MechanicsActuationState.Idle;
            return;
        }

        if (input.IsActionsSuppressed
            || input.ImminentSpecialMode is WorldSpecialMode.Pyretic or WorldSpecialMode.Freezing)
        {
            _state = MechanicsActuationState.WaitingWindow;
            return;
        }

        if (meta.EarliestTriggerSec > 0f && input.NowSec < meta.EarliestTriggerSec)
        {
            _state = MechanicsActuationState.WaitingWindow;
            return;
        }

        if (_worldInteraction is null)
        {
            _state = MechanicsActuationState.WaitingWindow;
            return;
        }

        var startY = float.IsFinite(seg.StartY) ? seg.StartY : input.PlayerPos3D.Y;
        var searchPos = new Vector3(seg.StartXZ.X, startY, seg.StartXZ.Y);
        var searchRadius = MathF.Max(meta.TriggerRadiusYalms, DefaultInteractReachYalms) + InteractSearchPaddingYalms;

        WorldInteractableSnapshot snap = default;
        var found = false;
        if (meta.TargetDataId != 0u)
        {
            found = _worldInteraction.TryFindNearestInteractable(
                meta.TargetDataId,
                searchPos,
                searchRadius,
                includeBattleNpcs: true,
                out snap);
        }
        else if (meta.TargetEntityId != 0UL)
        {
            found = _worldInteraction.TryGetInteractable(meta.TargetEntityId, out snap)
                && snap.IsTargetable
                && snap.IsInteractable;
        }

        if (!found || snap.EntityId == 0UL)
        {
            _state = MechanicsActuationState.WaitingWindow;
            return;
        }

        var reach = MathF.Max(
            meta.TriggerRadiusYalms > 0.1f ? meta.TriggerRadiusYalms : DefaultInteractReachYalms,
            DefaultInteractReachYalms + snap.HitboxRadiusYalms);
        var distToInteractable = Vector3.Distance(input.PlayerPos3D, snap.PositionYalms);
        if (!float.IsFinite(distToInteractable) || distToInteractable > reach)
        {
            _state = input.ControlMovement ? MechanicsActuationState.Approaching : MechanicsActuationState.WaitingWindow;
            return;
        }

        if (input.IsPlayerCasting)
        {
            _state = MechanicsActuationState.WaitingWindow;
            return;
        }

        requestStopMove = true;

        // 保存原战斗目标并设置受有界 TTL 约束的自动选敌暂缓，防止 TargetSelector 抢切或把还原误判为手动选目标。
        var prevTargetId = input.CurrentTargetObjectId ?? 0UL;
        _savedTargetObjectId = prevTargetId;
        _savedTargetDataId = input.CurrentTargetDataId;
        _interactedEntityId = snap.EntityId;
        if (_targetSelector is not null)
        {
            _targetSelector.SetExternalSuspendAutoTarget(true);
            _autoTargetSuspended = true;
            _autoTargetSuspendUntilMs = checked(input.NowMs + MaxAutoTargetSuspendTtlMs);
        }

        // 在发起交互前以纯只读 ReadActionQueue 捕获动作序号，绝不调用会修改全局基线的 ReadActionSequence。
        var hasPreSeq = TryReadPureActionSequence(out var preSeq);

        if (!_worldInteraction.TryInteract(snap.EntityId, checkLineOfSight: true))
        {
            ReleaseAutoTargetSuspend();
            _state = MechanicsActuationState.WaitingWindow;
            return;
        }

        didInteract = true;
        _awaitingTargetRestore = true;

        // 锁入在途确认期，直到状态翻转/续期或交互物消失，避免重复交互。
        var lockMs = ComputeInFlightLockDurationMs(input.EstimatedRttMs);
        _inFlightActive = true;
        _inFlightIsDutyAction = false;
        _inFlightAffordanceId = meta.AffordanceId;
        _inFlightActionId = 0u;
        _inFlightEntityId = snap.EntityId;
        _inFlightSubmittedAtMs = input.NowMs;
        _inFlightLockUntilMs = checked(input.NowMs + lockMs);
        _inFlightHasPreActionSeq = hasPreSeq;
        _inFlightPreActionSeq = preSeq;
        _inFlightPreCharges = 0;
        _inFlightPreStateMask = input.TraversalState.ActiveMask;
        _inFlightPreStateExpiry = input.TraversalState.StateExpiryBuffer;
        _inFlightExpectedStateAfter = meta.ExpectedStateAfter;
        _inFlightStateOp = meta.StateOp;
        _inFlightDutySlot = 0;
        _state = MechanicsActuationState.InFlightPending;
    }

    private void EvaluateDutyAction(
        in MechanicsActuationFrameInput input,
        in TrajectorySegment seg,
        in TrajectoryActionMeta meta,
        out bool requestStopMove,
        out bool requestHoldCasts)
    {
        requestStopMove = false;
        requestHoldCasts = false;

        // 纯辅助模式：未开启 AutoUseMechanicDutyActions 时绝不提交特殊技能。
        if (!input.AutoUseMechanicDutyActions)
        {
            _shouldCancelPendingDutyAction = true;
            _state = MechanicsActuationState.Idle;
            return;
        }

        if (input.IsActionsSuppressed
            || input.ImminentSpecialMode is WorldSpecialMode.Pyretic or WorldSpecialMode.Freezing)
        {
            _shouldCancelPendingDutyAction = true;
            _state = MechanicsActuationState.WaitingWindow;
            return;
        }

        // 若目标状态已覆盖到本段截止时刻（排除即将过期的 Buff 续期规划），无需再次触发并进入短暂冷却抑制。
        var traversal = input.TraversalState;
        var requiredUntilSec = ResolveRequiredUntilSec(in seg, input.NowSec);
        if (meta.StateOp != AffordanceStateOp.None
            && IsStateOutcomeSatisfied(in traversal, meta.ExpectedStateAfter, meta.StateOp, requiredUntilSec))
        {
            _shouldCancelPendingDutyAction = true;
            EnterCooldownSuppress(meta.AffordanceId, meta.DutyActionId, checked(input.NowMs + PostConfirmHysteresisMs));
            return;
        }

        var slot = input.TraversalState.GetDutyAction(meta.DutyActionSlot);
        var actionId = meta.DutyActionId != 0u ? meta.DutyActionId : slot.EffectiveActionId;
        if (actionId == 0u || (!slot.IsActive && meta.DutyActionId == 0u))
        {
            _state = MechanicsActuationState.WaitingWindow;
            return;
        }

        // 以相对 NowSec 的差值换算毫秒，避免高运行时间下 float * 1000f 的精度漂移。
        var earliestMs = meta.EarliestTriggerSec > 0f && float.IsFinite(meta.EarliestTriggerSec)
            ? checked(input.NowMs + (long)MathF.Floor((meta.EarliestTriggerSec - input.NowSec) * 1000f))
            : input.NowMs;
        if (input.NowMs < earliestMs)
        {
            _state = MechanicsActuationState.WaitingWindow;
            return;
        }

        var deadlineSec = seg.DeadlineSec > 0f && float.IsFinite(seg.DeadlineSec)
            ? seg.DeadlineSec
            : (seg.DepartAtSec > input.NowSec ? seg.DepartAtSec + 1.5f : input.NowSec + 3.0f);
        var deadlineMs = Math.Max(
            checked(input.NowMs + 200L),
            checked(input.NowMs + (long)MathF.Ceiling((deadlineSec - input.NowSec) * 1000f)));
        var ponrMs = Math.Max(earliestMs, checked(deadlineMs - 250L));

        var castTimeMs = slot.CastTimeSec > 0f && float.IsFinite(slot.CastTimeSec)
            ? slot.CastTimeSec * 1000f
            : 0f;
        var targetY = float.IsFinite(seg.EndY) ? seg.EndY : input.PlayerPos3D.Y;
        var targetLoc = new Vector3(seg.EndXZ.X, targetY, seg.EndXZ.Y);

        var req = new MechanicActionScheduleRequest(
            ActionId: actionId,
            DutyActionSlot: meta.DutyActionSlot,
            EarliestMs: earliestMs,
            PonrMs: ponrMs,
            DeadlineMs: deadlineMs,
            IsGcd: slot.IsGcd,
            CastTimeMs: castTimeMs,
            IsTargetArea: slot.IsTargetArea,
            TargetLocation: targetLoc,
            TargetObjectId: input.PlayerObjectId,
            Priority: SprintSchedulePriority.MandatoryHard,
            Source: ScheduleSource);

        if (req.RequiresCastPreparation(input.NowMs, input.GcdRemainingMs))
        {
            requestStopMove = true;
            requestHoldCasts = true;
        }

        _pendingSubmitMeta = meta;
        _pendingSubmitState = input.TraversalState;
        _pendingSubmitRttMs = input.EstimatedRttMs;
        _pendingSubmitHasActionSeq = TryReadPureActionSequence(out _pendingSubmitActionSeq);
        _hasPendingSubmitSnapshot = true;
        _pendingDutyActionRequest = req;
        _hasPendingDutyAction = true;
        _state = MechanicsActuationState.WaitingWindow;
    }

    private void UpdateInFlightPending(in MechanicsActuationFrameInput input)
    {
        // 第 2 层：仅当观测到语义确认时才提前释放；绝不因 RTT 内冷却仍显示就绪而重复触发！
        var traversal = input.TraversalState;
        var confirmed = false;
        if (_inFlightStateOp != AffordanceStateOp.None)
        {
            confirmed = IsStateTransitionConfirmed(
                _inFlightPreStateMask,
                in _inFlightPreStateExpiry,
                in traversal,
                _inFlightExpectedStateAfter,
                _inFlightStateOp);

            // Set 续期（原状态位已置位、仅延长过期时刻）也可通过动作序号推进 + 充能/冷却消耗确认。
            if (!confirmed
                && _inFlightStateOp == AffordanceStateOp.Set
                && _inFlightIsDutyAction
                && (_inFlightPreStateMask & _inFlightExpectedStateAfter) == _inFlightExpectedStateAfter
                && IsDutyActionConsumptionConfirmed(in traversal))
            {
                confirmed = true;
            }
        }
        else if (_inFlightIsDutyAction)
        {
            confirmed = IsDutyActionConsumptionConfirmed(in traversal);
        }
        else if (_inFlightEntityId != 0UL && _worldInteraction is not null)
        {
            // 非状态类交互物（如一次性开关/采集）：交互体消失或变为不可交互即视为确认。
            confirmed = !_worldInteraction.TryGetInteractable(_inFlightEntityId, out var live)
                || !live.IsTargetable
                || !live.IsInteractable;
        }

        if (confirmed)
        {
            var affId = _inFlightAffordanceId;
            var actId = _inFlightActionId;
            ClearInFlightLock();
            _retryCount = 0;
            // 第 3 层：确认后滞回 >= 500ms，阻止旧求解纪元把刚生效的状态再次切回。
            EnterCooldownSuppress(affId, actId, checked(input.NowMs + PostConfirmHysteresisMs));
            return;
        }

        if (input.NowMs >= _inFlightLockUntilMs)
        {
            var affId = _inFlightAffordanceId;
            var actId = _inFlightActionId;
            var elapsedMs = input.NowMs - _inFlightSubmittedAtMs;
            ClearInFlightLock();
            _retryCount++;

            if (CombatLog.IsActive)
            {
                CombatLog.Warning(
                    CombatLogCategory.Sched,
                    "mech.actuation.unconfirmed_timeout",
                    nameof(MechanicsActuationCoordinator),
                    null,
                    CombatLog.Field("affordanceId", affId),
                    CombatLog.Field("actionId", actId),
                    CombatLog.Field("elapsedMs", elapsedMs),
                    CombatLog.Field("retryCount", _retryCount));
            }

            if (_retryCount >= MaxUnconfirmedRetries)
            {
                _retryCount = 0;
                EnterCooldownSuppress(affId, actId, checked(input.NowMs + 800L));
            }
            else
            {
                _state = MechanicsActuationState.WaitingWindow;
            }
        }
    }

    private bool TryProcessTargetRestore(in MechanicsActuationFrameInput input)
    {
        var currentTarget = input.CurrentTargetObjectId ?? 0UL;

        // 超过有界 TTL 后直接收尾，绝不延迟覆写玩家目标。
        if (_autoTargetSuspended && input.NowMs >= _autoTargetSuspendUntilMs)
        {
            _awaitingTargetRestore = false;
            ReleaseAutoTargetSuspend();
            return false;
        }

        // 目标仍停留在先前战斗目标上（客户端交互未改硬目标）——无需恢复，继续观察直到 TTL 或结束。
        if (currentTarget == _savedTargetObjectId && _savedTargetObjectId != _interactedEntityId)
        {
            if (input.NowMs - _inFlightSubmittedAtMs >= 150L)
            {
                _awaitingTargetRestore = false;
                ReleaseAutoTargetSuspend();
            }
            return false;
        }

        // 若目标被交互切到了交互物本身：静默还原至交互前的目标并通知快照源避免误判手动切目标。
        if (currentTarget == _interactedEntityId && _interactedEntityId != 0UL)
        {
            var restored = false;
            if (_targets is not null)
            {
                if (_savedTargetObjectId == 0UL)
                {
                    _targets.ClearTarget();
                    restored = true;
                }
                else
                {
                    restored = _targets.TryRestoreTarget(_savedTargetObjectId, _interactedEntityId);
                    if (!restored && _savedTargetDataId != 0u)
                    {
                        restored = _targets.TrySetMechanicTarget(_savedTargetObjectId, _savedTargetDataId, _interactedEntityId)
                            || _targets.TrySetHostileTarget(_savedTargetObjectId, _savedTargetDataId, _interactedEntityId);
                    }
                }
            }

            if (restored)
                _snapshotSource?.OnProgrammaticTargetSelected(_savedTargetObjectId);

            _awaitingTargetRestore = false;
            ReleaseAutoTargetSuspend();
            return restored;
        }

        // 目标既不是交互物也不是原目标：说明玩家手动切了新目标，立即尊重玩家并放开自动选敌暂缓。
        _awaitingTargetRestore = false;
        ReleaseAutoTargetSuspend();
        return false;
    }

    private void ReleaseAutoTargetSuspend()
    {
        if (!_autoTargetSuspended)
            return;

        _autoTargetSuspended = false;
        _autoTargetSuspendUntilMs = 0L;
        _targetSelector?.SetExternalSuspendAutoTarget(false);
    }

    private void ClearInFlightLock()
    {
        _inFlightActive = false;
        _inFlightIsDutyAction = false;
        _inFlightAffordanceId = 0u;
        _inFlightActionId = 0u;
        _inFlightEntityId = 0UL;
        _inFlightSubmittedAtMs = 0L;
        _inFlightLockUntilMs = 0L;
        _inFlightHasPreActionSeq = false;
        _inFlightPreActionSeq = 0;
        _inFlightPreCharges = 0;
        _inFlightPreStateMask = TraversalStateMask.None;
        _inFlightPreStateExpiry = default;
        _inFlightExpectedStateAfter = TraversalStateMask.None;
        _inFlightStateOp = AffordanceStateOp.None;
        _inFlightDutySlot = 0;
    }

    private void EnterCooldownSuppress(uint affordanceId, uint actionId, long untilMs)
    {
        _suppressedAffordanceId = affordanceId;
        _suppressedActionId = actionId;
        _cooldownSuppressUntilMs = untilMs;
        _state = MechanicsActuationState.CooldownSuppress;
    }

    private bool IsSuppressed(uint affordanceId, uint actionId, long nowMs)
    {
        if (nowMs >= _cooldownSuppressUntilMs)
            return false;
        if (affordanceId != 0u && affordanceId == _suppressedAffordanceId)
            return true;
        if (actionId != 0u && actionId == _suppressedActionId)
            return true;
        return false;
    }

    private bool TryReadPureActionSequence(out ushort sequence)
    {
        if (_actions?.ReadActionQueue() is { } queue)
        {
            sequence = queue.Sequence;
            return true;
        }

        sequence = 0;
        return false;
    }

    private bool IsDutyActionConsumptionConfirmed(in TraversalStateSnapshot currentState)
    {
        var slot = currentState.GetDutyAction(_inFlightDutySlot);
        var seqAdvanced = _inFlightHasPreActionSeq
            && TryReadPureActionSequence(out var liveSeq)
            && liveSeq != _inFlightPreActionSeq;
        var consumed = slot.MaxCharges > 0
            ? slot.CurrentCharges < _inFlightPreCharges
            : (!slot.IsReadyNow || slot.CooldownRemainingSec > 0.05f);
        return seqAdvanced && consumed;
    }

    private static float ResolveRequiredUntilSec(in TrajectorySegment seg, float nowSec)
    {
        if (seg.DeadlineSec > 0f && float.IsFinite(seg.DeadlineSec))
            return seg.DeadlineSec;
        if (seg.DepartAtSec > nowSec && float.IsFinite(seg.DepartAtSec))
            return seg.DepartAtSec;
        return 0f;
    }

    private static bool IsStateOutcomeSatisfied(
        in TraversalStateSnapshot currentState,
        TraversalStateMask expectedMask,
        AffordanceStateOp op,
        float requiredUntilSec)
    {
        var currentMask = currentState.ActiveMask;
        switch (op)
        {
            case AffordanceStateOp.Set:
                if (expectedMask == TraversalStateMask.None || (currentMask & expectedMask) != expectedMask)
                    return false;
                if (requiredUntilSec > 0f && float.IsFinite(requiredUntilSec))
                {
                    var bits = (byte)expectedMask;
                    for (var bit = 0; bit < 8; bit++)
                    {
                        if ((bits & (1 << bit)) == 0)
                            continue;
                        var exp = currentState.GetStateExpirySec(bit);
                        if (exp > 0f && float.IsFinite(exp) && exp < requiredUntilSec)
                            return false;
                    }
                }
                return true;

            case AffordanceStateOp.Clear:
                return currentMask == expectedMask;

            case AffordanceStateOp.Toggle:
                return currentMask == expectedMask;

            default:
                return false;
        }
    }

    private static bool IsStateTransitionConfirmed(
        TraversalStateMask preMask,
        in StateExpiryBuffer8 preExpiry,
        in TraversalStateSnapshot currentState,
        TraversalStateMask expectedMask,
        AffordanceStateOp op)
    {
        var currentMask = currentState.ActiveMask;
        if (op == AffordanceStateOp.Set)
        {
            if (expectedMask == TraversalStateMask.None || (currentMask & expectedMask) != expectedMask)
                return false;
            if (currentMask != preMask)
                return true;

            // 状态位原已激活（即将过期 Buff 续期）：仅当任一目标位过期时刻显著延后（或变为无上限）时确认。
            var bits = (byte)expectedMask;
            for (var bit = 0; bit < 8; bit++)
            {
                if ((bits & (1 << bit)) == 0)
                    continue;
                var prevExp = preExpiry[bit];
                var liveExp = currentState.GetStateExpirySec(bit);
                if (prevExp > 0f && float.IsFinite(prevExp)
                    && (liveExp <= 0f || !float.IsFinite(liveExp) || liveExp > prevExp + 0.25f))
                {
                    return true;
                }
            }
            return false;
        }

        if (currentMask == preMask)
            return false;

        return op switch
        {
            AffordanceStateOp.Clear => (currentMask & (preMask & ~expectedMask)) == 0,
            AffordanceStateOp.Toggle => currentMask == expectedMask,
            _ => false
        };
    }
}
