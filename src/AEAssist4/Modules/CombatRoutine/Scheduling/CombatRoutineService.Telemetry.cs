using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.Log;
using Dalamud.Game.DutyState;

namespace AEAssist4.CombatRoutine;

// 在帧发布边界重置动作诊断与副本状态。
public sealed partial class CombatRoutineService
{
    private LogPeriodicGate _targetSelectorFaultGate;
    private LogChangeGate _executionGate;
    private LogChangeGate _actionNotUsableGate;
    private LogChangeGate _itemNotUsableGate;
    private LogKeyChangeGate _resolveMissGate;
    // 使用 int 枚举值作键，避免每帧调用 ToString() 产生装箱。
    private LogChangeGate _targetResolveGate;
    // 目录声明把作者意图里的目标改掉时的那条 Warning（键取生效的目标种类：枚举不进 key，见上面那条注释）。
    private LogChangeGate _declaredTargetGate;

    private void OnDutyWiped(IDutyStateEventArgs args)
    {
        _partyCooldownTracker.Reset();
        FaceAwayController.Stop();
        ClearActivityState();
        _telemetry.OnWipe();
    }

    // 会话边界重置带键/带状态门控，保留纯时间型 LogPeriodicGate。
    private void ResetGates()
    {
        _telemetry?.ResetGates(_rotation);
        _executionGate.Reset();
        _nativeActionDiagnosticGate.Reset();
        _actionNotUsableGate.Reset();
        _itemNotUsableGate.Reset();
        _resolveMissGate.Reset();
        _targetResolveGate.Reset();
        _declaredTargetGate.Reset();
        _timelineCoordinator?.ResetDispatchGates();
        // 目标准入的两份会话状态：日志门控 + 视线拒绝记忆。不一起清的话，上一个 ACR 挡过的目标
        // 会在新 ACR 的前 400ms 里继续被跳过，而日志里看不出这是跨会话的残留。
        _targetAdmissionLog.Reset();
        _rejections.Reset();
        _burstSuppressedUntilMs = long.MinValue;
        _burstScope = null;
        _burstObservedInCombat = false;
    }
}
