using System.Numerics;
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
    private readonly ICondition? _condition;
    private readonly HazardPrimitive[] _hazardScratch = new HazardPrimitive[SolverWorkspace.MaxHazards];
    private bool _wasActive;
    private bool _wasControllingMovement;
    private bool _lastCpLoggedDutyActive;
    private bool _lastCpLoggedActive;
    private string _lastCpLoggedSkipReason = string.Empty;
    private string _lastCpLoggedReason = string.Empty;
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
        ICondition? condition = null)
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
    }

    /// <inheritdoc />
    public int Priority => UpdatePriorities.MovementArbitration;

    /// <summary>当前运动仲裁器持锁者。</summary>
    public MovementOwner CurrentOwner => _arbiter.Owner;

    /// <summary>最近一次运动仲裁持锁原因。</summary>
    public MovementLockReason LastLockReason => _arbiter.LastLockReason;

    /// <summary>当前宏观导航控制器状态。</summary>
    public MacroNavigationStatus MacroStatus => _macroController.Status;

    /// <summary>宏观寻路当前是否被手动输入、微观避险、战斗走位、读条保护或 Navex 异步规划阻塞/抢占。</summary>
    public bool IsMacroMovementBlocked => IsMacroMovementBlockedBy(_arbiter, _macroController);

    /// <summary>按仲裁器与 Navex 控制器状态判定宏观寻路是否正被外部阻塞或抢占（供统一运动与副本流程共用）。</summary>
    internal static bool IsMacroMovementBlockedBy(MovementArbiter? arbiter, MacroNavexController? macroController)
    {
        if (arbiter is not null)
        {
            if (arbiter.IsStopFlushActive)
                return true;

            if (arbiter.Owner is MovementOwner.UserManualOverride
                or MovementOwner.MicroSolver
                or MovementOwner.CombatPositioning)
            {
                return true;
            }

            if (arbiter.LastLockReason is MovementLockReason.ManualOverride
                or MovementLockReason.ManualHysteresis
                or MovementLockReason.MicroHazard
                or MovementLockReason.MicroFacing
                or MovementLockReason.MicroHoldClear
                or MovementLockReason.MicroStopFlush
                or MovementLockReason.MacroCastHold
                or MovementLockReason.CombatPositioningDirect
                or MovementLockReason.CombatPositioningNavex
                or MovementLockReason.CombatPositioningCastHold)
            {
                return true;
            }
        }

        return macroController is { Status: MacroNavigationStatus.Planning };
    }

    /// <inheritdoc />
    public void OnFrameworkUpdate()
    {
        if (_disposed)
            return;

        var controlMove = _configuration.Mechanics.Enabled && _configuration.Mechanics.ControlMovement;
        var dutyFlowActive = _configuration.DutyFlow.Enabled;
        if (_wasControllingMovement && !controlMove)
            _arbiter.ReleaseMicroOwnership();
        _wasControllingMovement = controlMove;

        var active = (dutyFlowActive || controlMove)
            && !_configuration.ShouldDisableInPvp(_duty.IsPvP());
        if (!active || _objectTable.LocalPlayer is not { } player)
        {
            Release();
            return;
        }

        _wasActive = true;
        _arbiter.ArrivalDeadbandYalms = _configuration.Mechanics.Coop.ArrivalDeadbandYalms;
        var micro = controlMove ? _micro.LatestMicroRequest : MicroMovementRequest.None;
        var macro = dutyFlowActive ? _macro.LatestMacroRequest : MacroMovementRequest.None;
        var nowMs = _clock.ElapsedMs;
        var nowSec = nowMs / 1000f;

        var combatPositioningReq = CombatPositioningRequest.None;
        if (dutyFlowActive && _combatPositioning is not null)
        {
            var dutyCtx = _dutyContextSource?.CurrentDutyContext ?? CombatPositioningDutyContext.None;
            var rangeFeedback = _rangeFeedbackSource?.LatestRangeFeedback ?? CombatPositioningRangeFeedback.None;
            var hazardCount = _mechanicsCoordinator is not null
                ? _mechanicsCoordinator.CopyResolvedHazardPrimitives(_hazardScratch)
                : 0;
            var hardHazardMargin = _configuration.Mechanics.Coop.SafetyMarginYalms;
            var preferredHazardMargin = hardHazardMargin + _configuration.Mechanics.Coop.ExtraSafetyClearanceYalms;
            combatPositioningReq = _combatPositioning.UpdateFromCapturedFrame(
                in dutyCtx,
                in rangeFeedback,
                _hazardScratch.AsSpan(0, hazardCount),
                _navigation,
                nowSec,
                enabled: _configuration.DutyFlow.EnableNonBossCombatMovement,
                hazardSafetyMarginYalms: preferredHazardMargin,
                hardHazardSafetyMarginYalms: hardHazardMargin);
            LogCombatPositioningTransition(in dutyCtx, _combatPositioning.LastDiagnostics);
        }
        else
        {
            _combatPositioning?.Reset();
            ResetCombatPositioningLogState();
        }

        var isCastingOutsideSlidecast = IsCastingOutsideSlidecast(player);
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

        _arbiter.Update(
            player.Position,
            in micro,
            in combatPositioningReq,
            in macro,
            nowSec,
            isCastingOutsideSlidecast,
            gcdRemainingMs,
            needStopBeforeNextCast,
            stopFlushMarginMs,
            plannedNextCastMs);

        var inCombat = _condition is not null && _condition[ConditionFlag.InCombat];
        var shouldSampleCorridor = (macro.IsActive || combatPositioningReq.IsActive || inCombat)
            && (_configuration.Mechanics.ComputeIsEffectivelyActive() || dutyFlowActive);
        if (shouldSampleCorridor)
        {
            Span<Vector2> waypointsXZ = stackalloc Vector2[64];
            var wpCount = _macroController.CopyActiveWaypointsXZ(waypointsXZ);
            _patchSampler.UpdateFrame(player.Position, nowSec, activeWaypointsXZ: waypointsXZ[..wpCount]);
        }
    }

    private bool IsCastingOutsideSlidecast(IPlayerCharacter player)
    {
        var liveCast = _actions?.ReadCurrentCast();
        if (liveCast is { IsMountOrEventItem: true })
            return false;

        var isCasting = liveCast is { ActionId: > 0 } || player.IsCasting;
        if (!isCasting)
            return false;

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

    private void ResetCombatPositioningLogState()
    {
        _lastCpLoggedDutyActive = false;
        _lastCpLoggedActive = false;
        _lastCpLoggedSkipReason = string.Empty;
        _lastCpLoggedReason = string.Empty;
    }

    private void Release()
    {
        if (!_wasActive)
            return;

        _wasActive = false;
        _wasControllingMovement = false;
        _combatPositioning?.Reset();
        ResetCombatPositioningLogState();
        _arbiter.Reset();
    }
}
