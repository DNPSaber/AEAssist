using System.Numerics;
using AEAssist4.Config;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Lifecycle;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Services;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Plugin.Services;

namespace AEAssist4.Movement;

/// <summary>
/// 统一运动的每帧驱动：汇总避险与副本流程的移动意图，交给 <see cref="MovementArbiter"/> 执行。
/// 两个来源都未启用时不调用任何移动或寻路接口。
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
    private bool _wasActive;
    private bool _wasControllingMovement;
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
        IMemApiAction? actions = null)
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
    }

    /// <inheritdoc />
    public int Priority => UpdatePriorities.MovementArbitration;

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
        var nowSec = _clock.ElapsedMs / 1000f;

        var isCastingOutsideSlidecast = IsCastingOutsideSlidecast(player);
        var gcdRemainingMs = _actions?.GetRemainingGCDMs() ?? float.PositiveInfinity;
        _arbiter.Update(player.Position, in micro, in macro, nowSec, isCastingOutsideSlidecast, gcdRemainingMs);

        if (macro.IsActive && _configuration.Mechanics.ComputeIsEffectivelyActive())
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

    private void Release()
    {
        if (!_wasActive)
            return;

        _wasActive = false;
        _wasControllingMovement = false;
        _arbiter.Reset();
    }
}
