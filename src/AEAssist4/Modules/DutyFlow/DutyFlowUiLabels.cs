using System.Numerics;
using AEAssist4.ImGuiEx.Safety;

namespace AEAssist4.DutyFlow;

/// <summary>副本流程外层状态与防卡死阶段的本地化标签与语义颜色映射。</summary>
internal static class DutyFlowUiLabels
{
    /// <summary>返回副本循环状态的本地化显示文本。</summary>
    public static string CycleStateLabel(DutyCycleState state, bool isPaused)
    {
        if (isPaused)
            return App.Loc("dutyflow.state.paused"); // 已暂停

        return state switch
        {
            DutyCycleState.SwitchingJob => App.Loc("dutyflow.jobs.switching"), // 切换职业
            DutyCycleState.SelectingDuty => App.Loc("dutyflow.state.selecting"), // 选择副本
            DutyCycleState.Preparing => App.Loc("dutyflow.state.preparing"), // 战备维护
            DutyCycleState.OpeningPanel => App.Loc("dutyflow.state.opening_panel"), // 打开面板
            DutyCycleState.Queueing => App.Loc("dutyflow.state.queueing"), // 发起排本
            DutyCycleState.WaitingForMatch => App.Loc("dutyflow.state.waiting_match"), // 等待匹配
            DutyCycleState.EnteringDuty => App.Loc("dutyflow.state.entering"), // 进入副本
            DutyCycleState.RunningDuty => App.Loc("dutyflow.state.running"), // 副本推进中
            DutyCycleState.PostDutyLooting => App.Loc("dutyflow.state.looting"), // 掷骰战利品
            DutyCycleState.WaitingExitDelay => App.Loc("dutyflow.state.exit_delay"), // 准备退本
            DutyCycleState.LeavingDuty => App.Loc("dutyflow.state.leaving"), // 离开副本
            DutyCycleState.CooldownBetweenRuns => App.Loc("dutyflow.state.cooldown"), // 轮次间隔
            DutyCycleState.LoopMaintenance => App.Loc("dutyflow.loop.title"), // 循环维护
            DutyCycleState.Finished => App.Loc("dutyflow.state.finished"), // 已完成
            DutyCycleState.Error => App.Loc("dutyflow.state.error"), // 异常停止
            _ => App.Loc("dutyflow.state.stopped"), // 已停止
        };
    }

    /// <summary>返回副本循环状态对应的语义强调色。</summary>
    public static Vector4 CycleStateColor(DutyCycleState state, bool isPaused)
    {
        if (isPaused)
            return UiColors.StatePaused;

        return state switch
        {
            DutyCycleState.Error => UiColors.Error,
            DutyCycleState.Stopped => UiColors.StateStopped,
            _ => UiColors.StateRunning,
        };
    }

    /// <summary>返回防卡死看门狗阶段的本地化显示文本。</summary>
    public static string StuckStageLabel(StuckRecoveryStage stage) => stage switch
    {
        StuckRecoveryStage.MicroDeflect => App.Loc("dutyflow.stuck.deflect"), // 微偏脱困
        StuckRecoveryStage.NavexReplan => App.Loc("dutyflow.stuck.replan"), // 路径重算
        StuckRecoveryStage.AbortAndRequeue => App.Loc("dutyflow.stuck.abort"), // 即将中止
        _ => App.Loc("dutyflow.stuck.normal"), // 正常
    };
}
