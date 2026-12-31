using System.Numerics;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Lifecycle;
using AEAssist4.Framework.Log;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Services;
using AEAssist4.Mechanics;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Plugin.Services;

namespace AEAssist4.Movement;

/// <summary>
/// 统一运动的每帧驱动：汇总避险、战斗走位与副本流程的移动意图，交给 <see cref="MovementArbiter"/> 执行。
/// 全部来源都未启用时不调用任何移动或寻路接口。
/// </summary>
[Service]
public sealed class MovementService : IFrameworkUpdate, IDisposable
{
    private const long SlidecastWindowMaxMs = 450L;
    private const float VerticalTeleportThresholdYalms = 4.0f;
    private const float NonCombatHorizontalTeleportThresholdYalms = 12.0f;
    private const float LandingSettleDeltaYThresholdYalms = 0.05f;
    private const int LandingSettleRequiredFrames = 3;
    private const long LandingSettleHysteresisMs = 400L;
    private const long SelfTeleportMatchWindowMs = 500L;
    private const float SelfTeleportMatchRadiusSqYalms = 4.0f;
    private const float HoldPositionGravitySlackYalms = 12.0f;
    private const float CombatNavFailLogThrottleSec = 10f;

    private readonly Configuration _configuration;
    private readonly MovementArbiter _arbiter;
    private readonly RollingPatchSampler _patchSampler;
    private readonly IMicroMovementSource _micro;
    private readonly IMacroMovementSource _macro;
    private readonly IMemApiDuty _duty;
    private readonly MacroNavexController _macroController;
    private readonly IObjectTable _objectTable;
    private readonly IClock _clock;
    private readonly IMemApiAction? _actions;
    private readonly CombatPositioningController? _combatPositioning;
    private readonly ICombatPositioningDutyContextSource? _dutyContextSource;
    private readonly ICombatPositioningRangeFeedbackSource? _rangeFeedbackSource;
    private readonly MechanicsCoordinator? _mechanicsCoordinator;
    private readonly IMemApiNavigation? _navigation;
    private readonly ICasterMoveCommitmentChannel? _moveCommitment;
    private readonly IOutlookCastPreviewChannel? _outlookPreview;
    private readonly ICondition? _condition;
    private readonly IMemApiAura? _auras;
    private readonly IExternalFacingSource? _externalFacingSource;
    private readonly MechanicsPluginConflictGuard? _mechanicsConflictGuard;
    private readonly HazardPrimitive[] _hazardScratch = new HazardPrimitive[SolverWorkspace.MaxHazards];
    private bool _wasActive;
    private bool _wasControllingMovement;
    private bool _wasDutyFlowActive;
    private bool _hasLastPlayerPos;
    private Vector3 _lastPlayerPos3D;
    private long _lastSampleMs;
    private bool _transitAirborneActive;
    private int _landingSettleFrames;
    private long _transitSettleUntilMs;
    private bool _isInTransitLockout;
    private long _lastTransitLandedAtMs;
    private Vector3 _lastSelfTeleportOrigin3D;
    private Vector3 _lastSelfTeleportTarget3D;
    private long _lastSelfTeleportAtMs = long.MinValue;
    private bool _selfTeleportArrivalPending;
    private bool _selfTeleportSnapBackArmed;
    private bool _lastSelfTeleportWasHoldPosition;
    private bool _lastCpLoggedDutyActive;
    private bool _lastCpLoggedActive;
    private string _lastCpLoggedSkipReason = string.Empty;
    private string _lastCpLoggedReason = string.Empty;
    private float _nextCombatNavFailLogSec = float.NegativeInfinity;
    private long _lastArbitrationNowMs;
    private bool _disposed;

    /// <summary>构造统一运动驱动服务。</summary>
    public MovementService(
        Configuration configuration,
        MovementArbiter arbiter,
        RollingPatchSampler patchSampler,
        IMicroMovementSource micro,
        IMacroMovementSource macro,
        IMemApiDuty duty,
        MacroNavexController macroController,
        IObjectTable objectTable,
        IClock clock,
        IMemApiAction? actions = null,
        CombatPositioningController? combatPositioning = null,
        ICombatPositioningDutyContextSource? dutyContextSource = null,
        ICombatPositioningRangeFeedbackSource? rangeFeedbackSource = null,
        MechanicsCoordinator? mechanicsCoordinator = null,
        IMemApiNavigation? navigation = null,
        ICasterMoveCommitmentChannel? moveCommitment = null,
        ICondition? condition = null,
        IMemApiAura? auras = null,
        IExternalFacingSource? externalFacingSource = null,
        IOutlookCastPreviewChannel? outlookPreview = null,
        MechanicsPluginConflictGuard? mechanicsConflictGuard = null)
    {
        _configuration = configuration;
        _arbiter = arbiter;
        _patchSampler = patchSampler;
        _micro = micro;
        _macro = macro;
        _duty = duty;
        _macroController = macroController;
        _objectTable = objectTable;
        _clock = clock;
        _actions = actions;
        _combatPositioning = combatPositioning;
        _dutyContextSource = dutyContextSource;
        _rangeFeedbackSource = rangeFeedbackSource;
        _mechanicsCoordinator = mechanicsCoordinator;
        _navigation = navigation;
        _moveCommitment = moveCommitment;
        _condition = condition;
        _auras = auras;
        _externalFacingSource = externalFacingSource;
        _outlookPreview = outlookPreview;
        _mechanicsConflictGuard = mechanicsConflictGuard;
    }

    /// <inheritdoc />
    public int Priority => UpdatePriorities.MovementArbitration;

    /// <summary>当前运动仲裁器持锁者。</summary>
    public MovementOwner CurrentOwner => _arbiter.Owner;

    /// <summary>最近一次运动仲裁持锁原因。</summary>
    public MovementLockReason LastLockReason => _arbiter.LastLockReason;

    /// <summary>当前宏观导航控制器状态。</summary>
    public MacroNavigationStatus MacroStatus => _macroController.Status;

    /// <summary>当前是否处于跳板滞空/跨区转场及其落地稳定锁定期。</summary>
    public bool IsInTransitLockout => _isInTransitLockout;

    /// <summary>最近一次跳板/转场落地稳定完成时的单调时间戳（毫秒；未发生时为 0）。</summary>
    public long LastTransitLandedAtMs => _lastTransitLandedAtMs;

    /// <summary>当前宏观导航执行回执快照（供副本流程区分外部抢占与宏导航自身态）。</summary>
    public MovementMacroFeedback MacroFeedback => _arbiter.GetMacroFeedback();

    /// <summary>当前宏观寻路阻塞分类。</summary>
    public MovementMacroBlockKind MacroBlockKind => _arbiter.MacroBlockKind;

    /// <summary>宏观寻路当前是否仅到达吸附/回拉短停点。</summary>
    public bool IsMacroArrivedShort => _arbiter.IsMacroArrivedShort;

    /// <summary>宏观寻路当前连续失败次数。</summary>
    public int MacroConsecutiveFailures => _arbiter.MacroConsecutiveFailures;

    /// <summary>上一帧是否由宏观寻路驱动本地移动。</summary>
    public bool WasMacroDrivingMovement => _arbiter.WasMacroDrivingMovement;

    /// <summary>本服务实际执行最终运动仲裁的累计次数（同一 Update 至多一次）。</summary>
    public int ArbitrationCount { get; private set; }

    /// <summary>最近一次最终运动仲裁所属的 Update 序号（未执行为 0）。</summary>
    public long LastArbitrationUpdateSeq { get; private set; }

    /// <summary>是否建议战斗调度器暂缓新硬读条以完成移位。</summary>
    public bool ShouldHoldCastsForMovement => _arbiter.ShouldHoldCastsForMovement;

    /// <summary>最近一次 P11 仲裁是否读取到有效的 v3 纯前瞻只读“下一发读条”预告（非承诺、非冻结）。</summary>
    public bool HasOutlookCastPreview { get; private set; }

    /// <summary>最近一次 P11 仲裁读取到的只读“下一发读条”预告值；无预告时为 default。</summary>
    public OutlookCastPreview LastOutlookCastPreview { get; private set; }

    /// <summary>当前是否存在已受理且记账后的排队硬读条冻结（纯预告不会置位）。</summary>
    public bool IsPendingQueuedCastFreezeActive => _arbiter.IsPendingQueuedCastFreezeActive(_lastArbitrationNowMs);

    /// <summary>宏观寻路当前是否被手动输入、滞空转场、微观避险、战斗走位或读条保护等外部原因抢占（不含 Navex 自身 Planning 态）。</summary>
    public bool IsMacroMovementBlocked => IsMacroMovementBlockedBy(_arbiter, _macroController);

    /// <summary>按仲裁器状态判定宏观寻路是否正被外部合法抢占（严禁将宏导航自身 <c>Planning</c> 计为外部阻塞，避免看门狗自毁复位）。</summary>
    internal static bool IsMacroMovementBlockedBy(MovementArbiter? arbiter, MacroNavexController? macroController)
    {
        _ = macroController;
        if (arbiter is null)
            return false;

        if (arbiter.IsStopFlushActive)
            return true;

        if (arbiter.Owner is MovementOwner.UserManualOverride
            or MovementOwner.TransitLockout
            or MovementOwner.MicroSolver
            or MovementOwner.CombatPositioning)
        {
            return true;
        }

        // MacroDirect 与 MacroSetPos 均属于宏观主动推进，不视为外部阻塞。

        return arbiter.LastLockReason is MovementLockReason.ManualOverride
            or MovementLockReason.ManualHysteresis
            or MovementLockReason.AirborneOrTransit
            or MovementLockReason.MicroHazard
            or MovementLockReason.MicroFacing
            or MovementLockReason.MicroHoldClear
            or MovementLockReason.MicroStopFlush
            or MovementLockReason.MacroCastHold
            or MovementLockReason.CombatPositioningDirect
            or MovementLockReason.CombatPositioningNavex
            or MovementLockReason.CombatPositioningCastHold
            or MovementLockReason.CombatPositioningHold
            or MovementLockReason.ExternalFacing;
    }

    /// <inheritdoc />
    public void OnFrameworkUpdate()
    {
        // 复用框架派发的 Update 作用域；直接调用时自成一次 Update。
        using var updateLease = FrameworkUpdateScope.Enter();
        try
        {
            OnFrameworkUpdateCore();
        }
        catch
        {
            Release();
            throw;
        }
    }

    private void OnFrameworkUpdateCore()
    {
        if (_disposed)
            return;

        // 同一次 Update 只允许一次最终运动裁决：重复/重入调用直接返回，不通过第二次仲裁反向纠正用户或旧锚点。
        var updateScope = FrameworkUpdateScope.Current;
        if (updateScope is not null && !updateScope.TryBeginMovementArbitration())
            return;

        var mechanicsBlocked = _mechanicsConflictGuard?.EnforceAutoDisableIfBlocked(_configuration) == true;
        var controlMove = !mechanicsBlocked && _configuration.Mechanics.Enabled && _configuration.Mechanics.ControlMovement;
        var dutyFlowActive = _configuration.DutyFlow.Enabled;
        if (_wasControllingMovement && !controlMove)
            _arbiter.ReleaseMicroOwnership();
        _wasControllingMovement = controlMove;
        if (_wasDutyFlowActive && !dutyFlowActive)
        {
            _arbiter.ReleaseCombatPositioningOwnership();
            _arbiter.ReleaseMacroOwnership();
        }
        _wasDutyFlowActive = dutyFlowActive;

        var externalFacing = _externalFacingSource?.LatestExternalFacingRequest ?? ExternalFacingRequest.None;
        var hasExternalFacing = externalFacing.IsActive && float.IsFinite(externalFacing.FacingRadians);
        var active = (dutyFlowActive || controlMove || hasExternalFacing)
            && !_configuration.ShouldDisableInPvp(_duty.IsPvP());
        if (!active || _objectTable.LocalPlayer is not { } player)
        {
            Release();
            return;
        }

        var locoFlags = _auras?.ReadLocomotionFlags() ?? PlayerLocomotionFlags.None;
        var isBetweenAreas = (locoFlags & PlayerLocomotionFlags.IsBetweenAreas) != 0
            || (_condition is not null && (_condition[ConditionFlag.BetweenAreas] || _condition[ConditionFlag.BetweenAreas51]));
        var isOccupied = (locoFlags & PlayerLocomotionFlags.IsOccupied) != 0
            || (_condition is not null && (_condition[ConditionFlag.WatchingCutscene]
                || _condition[ConditionFlag.WatchingCutscene78]
                || _condition[ConditionFlag.OccupiedInCutSceneEvent]
                || _condition[ConditionFlag.OccupiedInQuestEvent]
                || _condition[ConditionFlag.OccupiedInEvent]));
        if (player.IsDead || isBetweenAreas || isOccupied)
        {
            Release();
            return;
        }

        _wasActive = true;
        _arbiter.ArrivalDeadbandYalms = _configuration.Mechanics.Coop.ArrivalDeadbandYalms;
        // 完整管线 Update 只消费本次 P5/P10 成功发布的槽位：P5 失败/跳帧或 P10 失败时，旧战斗运动请求与旧锚点都不可见。
        var pipelineUpdate = updateScope is { IsPipelineUpdate: true };
        CombatMovementPublication combatPublication = default;
        DutyMovementPublication dutyPublication = default;
        var hasCombatPublication = pipelineUpdate
            && updateScope!.TryGetCombatMovement(out combatPublication);
        var hasDutyPublication = pipelineUpdate
            && updateScope!.TryGetDutyMovement(out dutyPublication);
        var micro = controlMove
            ? (pipelineUpdate
                ? (hasCombatPublication ? combatPublication.MicroRequest : MicroMovementRequest.None)
                : _micro.LatestMicroRequest)
            : MicroMovementRequest.None;
        var macro = dutyFlowActive
            ? (pipelineUpdate
                ? (hasDutyPublication ? dutyPublication.MacroRequest : MacroMovementRequest.None)
                : _macro.LatestMacroRequest)
            : MacroMovementRequest.None;
        var nowMs = _clock.ElapsedMs;
        var nowSec = nowMs / 1000f;
        var inCombat = (_condition is not null && _condition[ConditionFlag.InCombat])
            || (_auras is not null && _auras.IsInCombat());

        var microWantsControl = micro.IsActive
            || micro.HoldPosition
            || (micro.LockedFacingRad is { } microFace && float.IsFinite(microFace));
        var hasActiveBoundedArena = _mechanicsCoordinator is { LastArenaGateAllows: true } mc
            && !mc.LastArenaBounds.IsUnbounded;
        var mechanicsCtx = controlMove
            ? new CombatPositioningMechanicsContext(
                IsControlMovementEnabled: true,
                IsMicroActivelyDriving: microWantsControl || _arbiter.IsMicroHoldActive(nowSec),
                IsBossEngaged: _mechanicsCoordinator?.IsBossEngaged ?? false,
                HasActiveBoundedArena: hasActiveBoundedArena,
                HasActivePlanarGoal: _mechanicsCoordinator is { LastEffectiveGoal.Kind: not GoalKind.None })
            {
                RequiresVerifiedPath = micro.RequiresVerifiedPath
            }
            : CombatPositioningMechanicsContext.None;

        var combatPositioningReq = CombatPositioningRequest.None;
        if (dutyFlowActive && _combatPositioning is not null)
        {
            var dutyCtx = pipelineUpdate
                ? (hasDutyPublication ? dutyPublication.DutyContext : CombatPositioningDutyContext.None)
                : (_dutyContextSource?.CurrentDutyContext ?? CombatPositioningDutyContext.None);
            var rangeFeedback = pipelineUpdate
                ? (hasCombatPublication ? combatPublication.RangeFeedback : CombatPositioningRangeFeedback.None)
                : (_rangeFeedbackSource?.LatestRangeFeedback ?? CombatPositioningRangeFeedback.None);
            var hazardCount = _mechanicsCoordinator is not null
                ? _mechanicsCoordinator.CopyResolvedHazardPrimitives(_hazardScratch)
                : 0;
            var hardHazardMargin = _configuration.Mechanics.Coop.SafetyMarginYalms;
            var preferredHazardMargin = hardHazardMargin + _configuration.Mechanics.Coop.ExtraSafetyClearanceYalms;
            var combatNav = _arbiter.CombatNavexController;
            var combatNavFeedback = new CombatPositioningNavexFeedback(
                combatNav.Status,
                combatNav.ConsecutiveFailures,
                combatNav.CurrentDestination);
            combatPositioningReq = _combatPositioning.UpdateFromCapturedFrame(
                in dutyCtx,
                in rangeFeedback,
                _hazardScratch.AsSpan(0, hazardCount),
                _navigation,
                nowSec,
                enabled: _configuration.DutyFlow.EnableNonBossCombatMovement,
                hazardSafetyMarginYalms: preferredHazardMargin,
                hardHazardSafetyMarginYalms: hardHazardMargin,
                navexFeedback: in combatNavFeedback,
                mechanicsContext: in mechanicsCtx);
            LogCombatPositioningTransition(in dutyCtx, _combatPositioning.LastDiagnostics);
            ObserveCombatNavexFailure(player.Position, in combatPositioningReq, nowSec);
        }
        else
        {
            _combatPositioning?.Reset();
            ResetCombatPositioningLogState();
        }

        var combatPositioningOwnsVerifiedRoute = combatPositioningReq.IsActive
            || combatPositioningReq.SuppressMacroFallback;
        // 宏观纯 3D SetPos 传送（无方向直走、非高空持位，例如高空拉 NPC 进战后立即落回地面点位）直接瞬移到已校地面坐标，
        // 不经存疑地面步行，不得因玩家此刻正悬于空中（不在 Navex 网格上）把 RequiresVerifiedPath 转为 HoldPosition 卡死在天上。
        var macroSetPosTeleport = macro.IsActive
            && macro.UseSetPos
            && !macro.HoldPosition
            && macro.DirectMoveDirection3D.LengthSquared() <= 1e-6f;
        // 实时战斗标志可早于避险快照到达，或战斗中无 CombatPositioning 接管时，严禁把地面约束放行给脱战宏导航；
        // 仅当帧停步（HoldPosition = true），不置 HasActiveHazard 以免自激续期 _microHoldUntilSec 导致 CombatPositioning 永久 YieldToPlanarMechanics。
        var combatStateKnown = _condition is not null || _auras is not null;
        var allowOffMeshTransitionBypass = combatStateKnown
            && !inCombat
            && !micro.CombatOnlyVerifiedPath
            && !combatPositioningOwnsVerifiedRoute
            && macro.IsActive
            && macro.AllowOffMeshTransition
            && (macro.BypassNavmesh || macro.DirectMoveDirection3D.LengthSquared() > 1e-6f);
        if (allowOffMeshTransitionBypass)
        {
            if (micro.RequiresVerifiedPath)
                micro = micro with { RequiresVerifiedPath = false };
            else if (micro.IsIdleFloorOnlyHold && !micro.IsActive && !micro.LockedFacingRad.HasValue)
                micro = MicroMovementRequest.None;
        }
        else if (micro.IsIdleFloorOnlyHold)
        {
            // 未通过宿主脱战与显式离网转场门禁时，禁止底层仲裁器豁免纯地格保守停步。
            micro = micro with { IsIdleFloorOnlyHold = false };
        }

        if (micro.RequiresVerifiedPath
            && !combatPositioningOwnsVerifiedRoute
            && !macroSetPosTeleport
            && (micro.CombatOnlyVerifiedPath || inCombat || (_condition is null && _auras is null)))
        {
            micro = micro with
            {
                RequiresVerifiedPath = false,
                CombatOnlyVerifiedPath = false,
                HoldPosition = true,
                HasActiveHazard = false
            };
        }

        var isCastingOutsideSlidecast = IsCastingOutsideSlidecast(player)
            || _arbiter.IsPendingQueuedCastFreezeActive(nowMs)
            || IsNativeQueuedHardcastPending();
        var isChannelFreezeActive = (_mechanicsCoordinator?.LastChannelFreezeActive == true)
            || _arbiter.IsChannelFreezeActive(nowMs);
        var gcdRemainingMs = _actions?.GetRemainingGCDMs() ?? float.PositiveInfinity;
        var needStopBeforeNextCast = false;
        var stopFlushMarginMs = MovementArbiter.DefaultStopFlushMarginMs;
        var plannedNextCastMs = 0;
        if (_moveCommitment is not null
            && _moveCommitment.TryGetLatest(nowMs, out var commitment)
            && commitment.IsValid
            && commitment.NeedStopBeforeNextCast
            && commitment.PlannedNextCastMs > 0)
        {
            needStopBeforeNextCast = true;
            stopFlushMarginMs = commitment.StopFlushMarginMs;
            plannedNextCastMs = commitment.PlannedNextCastMs;
        }

        // v3 纯前瞻只读预告：只在移动请求实际生效时推动 StopFlush 预停；不建立读条冻结、不证明已停稳、不写承诺通道。
        // 手动接管（手操移动）时完全不消费预告；过期/撤销/无计划由通道/调度器保证。
        var manualTakeover = _arbiter.IsManualTakeoverActive
            || _arbiter.LastLockReason is MovementLockReason.ManualOverride or MovementLockReason.ManualHysteresis;
        var outlookPreview = default(OutlookCastPreview);
        var hasOutlookPreview = _outlookPreview is not null
            && _outlookPreview.TryGetLatest(nowMs, out outlookPreview)
            && outlookPreview.IsValid
            && outlookPreview.CastTimeMs > 0
            && outlookPreview.TargetObjectId != 0UL
            && !manualTakeover;
        HasOutlookCastPreview = hasOutlookPreview;
        LastOutlookCastPreview = hasOutlookPreview ? outlookPreview : default;
        if (hasOutlookPreview && !needStopBeforeNextCast)
        {
            needStopBeforeNextCast = true;
            stopFlushMarginMs = outlookPreview.StopFlushMarginMs > 0
                ? outlookPreview.StopFlushMarginMs
                : MovementArbiter.DefaultStopFlushMarginMs;
            plannedNextCastMs = outlookPreview.CastTimeMs;
        }
        // 微移动请求自身未声明 StopFlush、且不是紧急破锁/危险逃生时，纯预告只补“预停”标记（不接管移动、不建冻结）。
        if (hasOutlookPreview
            && !micro.NeedStopBeforeNextCast
            && micro.PlannedNextCastMs <= 0
            && !micro.AllowEmergencyBreak
            && !micro.HasActiveHazard)
        {
            micro = micro with
            {
                NeedStopBeforeNextCast = true,
                StopFlushMarginMs = outlookPreview.StopFlushMarginMs > 0
                    ? outlookPreview.StopFlushMarginMs
                    : MovementArbiter.DefaultStopFlushMarginMs,
                PlannedNextCastMs = outlookPreview.CastTimeMs
            };
        }
        var preTeleportPos3D = player.Position;
        var macroSetPosHoldActive = macro.IsActive && macro.UseSetPos && macro.HoldPosition;
        var transitLockRemainingSec = UpdateTransitLockout(
            preTeleportPos3D,
            nowMs,
            inCombat,
            locoFlags,
            macroSetPosHoldActive,
            macro.Destination3D);

        ArbitrationCount++;
        LastArbitrationUpdateSeq = updateScope?.Sequence ?? 0;
        _lastArbitrationNowMs = nowMs;
        var decision = _arbiter.Update(
            preTeleportPos3D,
            in micro,
            in combatPositioningReq,
            in macro,
            nowSec,
            isCastingOutsideSlidecast,
            gcdRemainingMs,
            needStopBeforeNextCast,
            stopFlushMarginMs,
            plannedNextCastMs,
            isAirborneOrTransit: _isInTransitLockout,
            transitLockRemainingSec: transitLockRemainingSec,
            lastTransitLandedAtMs: _lastTransitLandedAtMs,
            externalFacing: in externalFacing,
            isChannelFreezeActive: isChannelFreezeActive);

        // 记录本次宏观 SetPos 起点与目标（不覆盖 _lastPlayerPos3D），以兼容单帧位置延迟与服务端回弹且精确消费抑制窗口。
        if (decision.TeleportApplied && _arbiter.LastTeleportDestination3D is { } teleportDest)
        {
            _lastSelfTeleportOrigin3D = preTeleportPos3D;
            _lastSelfTeleportTarget3D = teleportDest;
            _lastSelfTeleportAtMs = nowMs;
            _selfTeleportArrivalPending = true;
            _selfTeleportSnapBackArmed = false;
            _lastSelfTeleportWasHoldPosition = macro.HoldPosition;
        }

        // 仅在机制避险实际启用且非转场锁定时采样走廊可行走位图；有界首领场地内无宏观/战斗寻路时跳过走廊探测，避免浪费 Navex IPC。
        var shouldSampleCorridor = !_isInTransitLockout
            && !mechanicsBlocked
            && _configuration.Mechanics.ComputeIsEffectivelyActive()
            && (macro.IsActive || combatPositioningReq.IsActive || (inCombat && !hasActiveBoundedArena));
        if (shouldSampleCorridor)
        {
            Span<Vector2> waypointsXZ = stackalloc Vector2[64];
            var activeNavController = _arbiter.Owner == MovementOwner.CombatPositioning
                ? _arbiter.CombatNavexController
                : _macroController;
            var wpCount = activeNavController.CopyActiveWaypointsXZ(waypointsXZ);
            _patchSampler.UpdateFrame(player.Position, nowSec, activeWaypointsXZ: waypointsXZ[..wpCount]);
        }
    }

    private bool IsNativeQueuedHardcastPending()
        => _actions is not null
            && _actions.ReadActionQueue() is { ActionId: > 0 and var queuedId }
            && _actions.GetCastTimeMs(queuedId) > 0L;

    private bool IsCastingOutsideSlidecast(IPlayerCharacter player)
    {
        var liveCast = _actions?.ReadCurrentCast();
        var isCasting = liveCast is { ActionId: > 0 } || player.IsCasting;
        if (!isCasting)
            return false;

        // 坐骑、返回与任务道具/机关交互读条（Mount / EventItem）不可滑步，整段读条期间一律保持 CastHold。
        if (liveCast is { IsMountOrEventItem: true })
            return true;

        var totalSec = player.TotalCastTime;
        var currentSec = player.CurrentCastTime;
        if (float.IsFinite(totalSec) && totalSec > 0f && float.IsFinite(currentSec) && currentSec >= 0f)
        {
            var remainingMs = (long)MathF.Ceiling(MathF.Max(0f, totalSec - currentSec) * 1000f);
            return remainingMs > SlidecastWindowMaxMs;
        }

        // Cast started on the action manager before object cast-time fields populated:
        // conservatively treat as outside slidecast so movement never cancels a fresh cast.
        return true;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        Release();
    }

    private void LogCombatPositioningTransition(in CombatPositioningDutyContext dutyCtx, in CombatPositioningDiagnostics diag)
    {
        if (dutyCtx.IsActive)
        {
            var changed = !_lastCpLoggedDutyActive
                || diag.IsActive != _lastCpLoggedActive
                || !string.Equals(diag.SkipReason, _lastCpLoggedSkipReason, StringComparison.Ordinal)
                || (diag.IsActive && !string.Equals(diag.Reason, _lastCpLoggedReason, StringComparison.Ordinal));
            if (!changed)
                return;

            _lastCpLoggedDutyActive = true;
            _lastCpLoggedActive = diag.IsActive;
            _lastCpLoggedSkipReason = diag.SkipReason;
            _lastCpLoggedReason = diag.Reason;
            var distText = float.IsFinite(diag.TargetDistanceYalms) ? $"{diag.TargetDistanceYalms:F1}y" : "n/a";
            CoreLogger.Info(
                $"[CombatPositioning] active={diag.IsActive} skip={diag.SkipReason} reason={diag.Reason} role={diag.EffectiveRole} hostiles={diag.CapturedHostileCount} inCombat={diag.PartyOrPlayerInCombat} nonBossHold={dutyCtx.IsNonBossCombatHold} target=0x{diag.SelectedTargetId:X} dist={distText} navex={diag.PreferNavex}");
            return;
        }

        if (_lastCpLoggedDutyActive)
        {
            if (_lastCpLoggedActive)
                CoreLogger.Info("[CombatPositioning] active=False skip=DutyAnchorInactive");
            ResetCombatPositioningLogState();
        }
    }

    private float UpdateTransitLockout(
        Vector3 playerPos3D,
        long nowMs,
        bool inCombat,
        PlayerLocomotionFlags flags,
        bool macroSetPosHoldActive,
        Vector3 macroHoldDest3D)
    {
        // 仅跳板/强制腾空（Jumping61）与跨区读图触发滞空安全锁；严禁将纯普通起跳（IsNormalJumping）或战斗水平突进/击退锁死。
        var flagTransit = flags.HasSpecialJumping()
            || (flags & PlayerLocomotionFlags.IsBetweenAreas) != 0;

        var absDy = 0f;
        var hasTeleportDiscontinuity = false;
        var inSelfTeleportWindow = _lastSelfTeleportAtMs != long.MinValue
            && (nowMs - _lastSelfTeleportAtMs) is >= 0L and <= SelfTeleportMatchWindowMs;
        if (!inSelfTeleportWindow)
        {
            _selfTeleportArrivalPending = false;
            _selfTeleportSnapBackArmed = false;
            _lastSelfTeleportWasHoldPosition = false;
        }

        var suppressSelfTeleportDiscontinuity = false;
        if (inSelfTeleportWindow
            && float.IsFinite(playerPos3D.X)
            && float.IsFinite(playerPos3D.Y)
            && float.IsFinite(playerPos3D.Z))
        {
            if (_selfTeleportArrivalPending && MatchesSelfTeleportArrival(playerPos3D, _lastSelfTeleportTarget3D, _lastSelfTeleportWasHoldPosition))
            {
                suppressSelfTeleportDiscontinuity = true;
                _selfTeleportArrivalPending = false;
                _selfTeleportSnapBackArmed = true;
            }
            else if (_selfTeleportSnapBackArmed
                && Vector3.DistanceSquared(playerPos3D, _lastSelfTeleportOrigin3D) <= SelfTeleportMatchRadiusSqYalms)
            {
                suppressSelfTeleportDiscontinuity = true;
                _selfTeleportSnapBackArmed = false;
            }
        }

        if (_hasLastPlayerPos)
        {
            var dtSec = (nowMs - _lastSampleMs) / 1000f;
            if (float.IsFinite(playerPos3D.X) && float.IsFinite(playerPos3D.Y) && float.IsFinite(playerPos3D.Z)
                && float.IsFinite(_lastPlayerPos3D.X) && float.IsFinite(_lastPlayerPos3D.Y) && float.IsFinite(_lastPlayerPos3D.Z))
            {
                absDy = MathF.Abs(playerPos3D.Y - _lastPlayerPos3D.Y);
                if (dtSec > 0f && dtSec <= 0.5f)
                {
                    var dx = playerPos3D.X - _lastPlayerPos3D.X;
                    var dz = playerPos3D.Z - _lastPlayerPos3D.Z;
                    var deltaXZ = MathF.Sqrt((dx * dx) + (dz * dz));
                    // 处于 SetPos 高空持位期（或刚结束高空持位准备落地的过渡帧）且保持在悬停柱内时，重力下坠或抗重力重钉带来的纯垂直位移不得误触滞空安全锁。
                    var inActiveHoldColumn = macroSetPosHoldActive
                        && float.IsFinite(macroHoldDest3D.X)
                        && float.IsFinite(macroHoldDest3D.Y)
                        && float.IsFinite(macroHoldDest3D.Z)
                        && HorizontalDistanceSquared(playerPos3D, macroHoldDest3D) <= SelfTeleportMatchRadiusSqYalms
                        && playerPos3D.Y <= macroHoldDest3D.Y + 2.0f;
                    var inExitingHoldColumn = inSelfTeleportWindow
                        && _lastSelfTeleportWasHoldPosition
                        && float.IsFinite(_lastSelfTeleportTarget3D.X)
                        && float.IsFinite(_lastSelfTeleportTarget3D.Y)
                        && float.IsFinite(_lastSelfTeleportTarget3D.Z)
                        && HorizontalDistanceSquared(playerPos3D, _lastSelfTeleportTarget3D) <= SelfTeleportMatchRadiusSqYalms
                        && playerPos3D.Y <= _lastSelfTeleportTarget3D.Y + 2.0f
                        && playerPos3D.Y < _lastPlayerPos3D.Y;
                    var suppressHoldGravityDrop = deltaXZ <= NonCombatHorizontalTeleportThresholdYalms
                        && (inActiveHoldColumn || inExitingHoldColumn);
                    hasTeleportDiscontinuity = !suppressSelfTeleportDiscontinuity
                        && !suppressHoldGravityDrop
                        && (absDy > VerticalTeleportThresholdYalms
                            || (!inCombat && deltaXZ > NonCombatHorizontalTeleportThresholdYalms));
                }
            }
        }

        if (flagTransit || hasTeleportDiscontinuity)
        {
            _transitAirborneActive = true;
            _landingSettleFrames = 0;
            _transitSettleUntilMs = 0L;
            _isInTransitLockout = true;
        }
        else if (_transitAirborneActive)
        {
            if (_hasLastPlayerPos && absDy < LandingSettleDeltaYThresholdYalms)
            {
                _landingSettleFrames++;
                if (_landingSettleFrames >= LandingSettleRequiredFrames)
                {
                    _transitAirborneActive = false;
                    _transitSettleUntilMs = checked(nowMs + LandingSettleHysteresisMs);
                }
            }
            else
            {
                _landingSettleFrames = 0;
            }

            _isInTransitLockout = true;
        }
        else if (_isInTransitLockout)
        {
            if (nowMs >= _transitSettleUntilMs)
            {
                _isInTransitLockout = false;
                _lastTransitLandedAtMs = nowMs;
            }
        }

        _lastPlayerPos3D = playerPos3D;
        _lastSampleMs = nowMs;
        _hasLastPlayerPos = true;

        if (!_isInTransitLockout)
            return 0f;

        return _transitAirborneActive
            ? LandingSettleHysteresisMs / 1000f
            : MathF.Max(0f, (_transitSettleUntilMs - nowMs) / 1000f);
    }

    private void ObserveCombatNavexFailure(Vector3 playerPos, in CombatPositioningRequest req, float nowSec)
    {
        var combatNav = _arbiter.CombatNavexController;
        if (!req.IsActive || !req.PreferNavex || combatNav.ConsecutiveFailures == 0)
        {
            _nextCombatNavFailLogSec = float.NegativeInfinity;
            return;
        }

        if (combatNav.Status is not (MacroNavigationStatus.Failed or MacroNavigationStatus.PartialArrived or MacroNavigationStatus.StuckAborted)
            || combatNav.ConsecutiveFailures < 2
            || nowSec < _nextCombatNavFailLogSec)
        {
            return;
        }

        _nextCombatNavFailLogSec = nowSec + CombatNavFailLogThrottleSec;
        var target = req.Destination3D;
        var ready = _navigation is { IsAvailable: true, IsGroundReady: true };
        var startOnMesh = ready && (_navigation?.QueryGroundContains(playerPos, 3.0f) ?? false);
        var targetOnMesh = ready && (_navigation?.QueryGroundContains(target, 3.0f) ?? false);
        var connected = startOnMesh && targetOnMesh && (_navigation?.QueryGroundIsConnected(playerPos, target) ?? false);
        CoreLogger.Warning(
            $"[CombatPositioning] Navex {combatNav.Status} (x{combatNav.ConsecutiveFailures}, status={combatNav.LastPathStatus}, reason={req.Reason}): start=({playerPos.X:F1},{playerPos.Y:F1},{playerPos.Z:F1}) -> target=({target.X:F1},{target.Y:F1},{target.Z:F1}), ready={ready}, startOnMesh={startOnMesh}, targetOnMesh={targetOnMesh}, connected={connected}");
    }

    private static bool MatchesSelfTeleportArrival(Vector3 playerPos3D, Vector3 target3D, bool wasHoldPosition)
    {
        if (Vector3.DistanceSquared(playerPos3D, target3D) <= SelfTeleportMatchRadiusSqYalms)
            return true;

        if (!wasHoldPosition)
            return false;

        return HorizontalDistanceSquared(playerPos3D, target3D) <= SelfTeleportMatchRadiusSqYalms
            && playerPos3D.Y <= target3D.Y + 2.0f
            && playerPos3D.Y >= target3D.Y - HoldPositionGravitySlackYalms;
    }

    private static float HorizontalDistanceSquared(Vector3 a, Vector3 b)
    {
        var dx = a.X - b.X;
        var dz = a.Z - b.Z;
        return (dx * dx) + (dz * dz);
    }

    private void ResetCombatPositioningLogState()
    {
        _lastCpLoggedDutyActive = false;
        _lastCpLoggedActive = false;
        _lastCpLoggedSkipReason = string.Empty;
        _lastCpLoggedReason = string.Empty;
        _nextCombatNavFailLogSec = float.NegativeInfinity;
    }

    private void Release()
    {
        HasOutlookCastPreview = false;
        LastOutlookCastPreview = default;
        if (!_wasActive)
            return;

        _wasActive = false;
        _wasControllingMovement = false;
        _wasDutyFlowActive = false;
        _hasLastPlayerPos = false;
        _transitAirborneActive = false;
        _landingSettleFrames = 0;
        _transitSettleUntilMs = 0L;
        _isInTransitLockout = false;
        _lastSelfTeleportOrigin3D = Vector3.Zero;
        _lastSelfTeleportTarget3D = Vector3.Zero;
        _lastSelfTeleportAtMs = long.MinValue;
        _selfTeleportArrivalPending = false;
        _selfTeleportSnapBackArmed = false;
        _lastSelfTeleportWasHoldPosition = false;
        _combatPositioning?.Reset();
        ResetCombatPositioningLogState();
        _arbiter.Reset();
    }
}
