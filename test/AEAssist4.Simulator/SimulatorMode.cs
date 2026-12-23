namespace AEAssist4.Simulator;

/// <summary>
/// 模拟器的职业无关无人值守模式。互斥约束由 <c>Program.ParseMode</c> 保证；
/// <see cref="None"/> 表示交互窗口模式。
/// </summary>
public enum SimulatorMode : byte
{
    /// <summary>交互模式：打开模拟器窗口，等待人工操作。</summary>
    None,

    /// <summary><c>--combat-smoke</c>：切到战斗模块并校验 ACR 面板与切换链。</summary>
    CombatSmoke,

    /// <summary><c>--headless-smoke</c>：不开窗口、不碰 OpenGL，仅验证宿主装配与虚拟帧管线健康。</summary>
    HeadlessSmoke,

    /// <summary><c>--ui-test</c>：启动离屏 OpenGL ImGui 自动化测试与截图验收管线。</summary>
    UiTest,

    /// <summary><c>--replay-check</c>：不开窗口，用一份日志回放驱动模拟世界并打印时间轴阶段轨迹。</summary>
    ReplayCheck
}
