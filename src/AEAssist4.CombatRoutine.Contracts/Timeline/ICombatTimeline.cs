namespace AEAssist4.CombatRoutine.Contracts;

/// <summary>
/// 宿主提供给 ACR 的只读当前战斗时间轴快照（t=0 为战斗起点）；无时间轴时返回 null，由消费方降级为反应式。
/// </summary>
public interface ICombatTimeline
{
    /// <summary>当前生效的时间轴；null = 这一场没有可用时间轴。</summary>
    TimelineSchedule? Current { get; }

    /// <summary>当前阶段状态机快照；未启用阶段图或未进战斗时为默认值。</summary>
    TimelinePhaseState PhaseState => default;

    /// <summary>宿主按实时阶段与动态暂缓结算的当前爆发状态；无实时解释器时为默认值。</summary>
    TimelineBurstState BurstState => default;
}
