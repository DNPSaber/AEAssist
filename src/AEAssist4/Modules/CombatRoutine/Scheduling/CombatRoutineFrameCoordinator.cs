using AEAssist4.Config;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Lifecycle;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Framework.Windows;
using AEAssist4.Framework.Services;

namespace AEAssist4.CombatRoutine;

// 唯一生产 Update owner 固定采样、关联、作者交互、决策和提交的全序。
// CombatRoutine 帧协调器：发布 CombatFrame、驱动 scheduler 与 timeline。
[Service]
public sealed class CombatRoutineFrameCoordinator(
    RotationManager rotations,
    CombatRoutineHotkeys hotkeys,
    CombatRoutineService combatRoutine,
    TimelineInterpreter timeline,
    IBindingDispatcher dispatcher) : IFrameworkUpdate
{
    int IFrameworkUpdate.Priority => UpdatePriorities.CombatRoutine;

    // 首帧自动加载所有 ACR 包，确保插件启动后面板与开怪可用。
    private bool _autoLoaded;

    public void OnFrameworkUpdate()
    {
        using var update = FrameworkUpdateScope.Enter();
        if (!_autoLoaded)
        {
            _autoLoaded = true;
            if (!rotations.HasLoadedOnce)
                rotations.ReloadAll();
        }

        rotations.ProcessFrameRequests();
        combatRoutine.ProcessFrame(hotkeys, timeline, dispatcher);
    }
}
