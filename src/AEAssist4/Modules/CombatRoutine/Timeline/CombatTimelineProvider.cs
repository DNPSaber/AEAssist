using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.Di;

namespace AEAssist4.CombatRoutine;

/// <summary>
/// 把 Core 内部的 <see cref="CombatTimelineService"/> 暴露成 ACR 可解析的 <see cref="ICombatTimeline"/>。
/// 单独一层是为了让写入面只留在 Core，ACR 拿到的接口没有 setter。
/// </summary>
[Service(typeof(ICombatTimeline))]
public sealed class CombatTimelineProvider(CombatTimelineService source) : ICombatTimeline
{
    /// <summary>当前生效的时间轴；null = 没有。</summary>
    public TimelineSchedule? Current => source.Current;

    /// <summary>当前阶段状态快照。</summary>
    public TimelinePhaseState PhaseState => source.PhaseState;

    /// <summary>当前实时爆发状态。</summary>
    public TimelineBurstState BurstState => source.BurstState;

    /// <summary>宿主时间轴层对下一停手窗的预测快照。</summary>
    public TimelineDowntimeForecast DowntimeForecast => source.DowntimeForecast;
}
