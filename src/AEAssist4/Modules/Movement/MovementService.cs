using AEAssist4.Config;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Lifecycle;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Services;
using Dalamud.Plugin.Services;

namespace AEAssist4.Movement;

/// <summary>
/// 统一运动的每帧驱动：汇总避险与副本流程的移动意图，交给 <see cref="MovementArbiter"/> 执行。
/// 两个来源都未启用时不调用任何移动或寻路接口。
/// </summary>
[Service]
public sealed class MovementService : IFrameworkUpdate, IDisposable
{
    private readonly Configuration _configuration;
    private readonly MovementArbiter _arbiter;
    private readonly RollingPatchSampler _patchSampler;
    private readonly IMicroMovementSource _micro;
    private readonly IMacroMovementSource _macro;
    private readonly IMemApiDuty _duty;
    private readonly IMemApiNavigation _navigation;
    private readonly IObjectTable _objectTable;
    private readonly IClock _clock;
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
        IMemApiNavigation navigation,
        IObjectTable objectTable,
        IClock clock)
    {
        _configuration = configuration;
        _arbiter = arbiter;
        _patchSampler = patchSampler;
        _micro = micro;
        _macro = macro;
        _duty = duty;
        _navigation = navigation;
        _objectTable = objectTable;
        _clock = clock;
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

        if (macro.IsActive && _configuration.Mechanics.ComputeIsEffectivelyActive())
            _patchSampler.UpdateFrame(player.Position, nowSec, activeNavexPlanId: _navigation.CurrentPlanId);

        _arbiter.Update(player.Position, in micro, in macro, nowSec);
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
