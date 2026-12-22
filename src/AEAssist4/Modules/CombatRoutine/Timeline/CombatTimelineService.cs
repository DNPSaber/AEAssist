using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.Di;

namespace AEAssist4.CombatRoutine;

/// <summary>
/// 当前战斗时间轴在 Core 里的唯一可变引用。`CombatRoutineService` 在换轴/加载/拒绝时写入，
/// ACR 只能经 <see cref="ICombatTimeline"/> 读到同一份不可变快照与阶段状态。
///
/// 它不做解析、不做缓存：`TimelineSchedule` 构造时已经复制并冻结所有列表，写入后不会再改。
/// </summary>
[Service]
public sealed class CombatTimelineService
{
    /// <summary>当前快照；null = 这一场没有可用时间轴。</summary>
    public TimelineSchedule? Current { get; private set; }

    /// <summary>当前阶段状态机快照。</summary>
    public TimelinePhaseState PhaseState { get; private set; }

    /// <summary>宿主按实时阶段与动态暂缓结算的爆发状态。</summary>
    public TimelineBurstState BurstState { get; private set; } = TimelineBurstState.Empty;

    /// <summary>宿主时间轴层对下一停手窗的预测快照。</summary>
    public TimelineDowntimeForecast DowntimeForecast { get; private set; }

    /// <summary>发布一份新快照（换轴、加载失败、换 rotation 时都可以写 null）。</summary>
    public void Set(TimelineSchedule? schedule)
    {
        Current = schedule;
        if (schedule is null)
        {
            PhaseState = default;
            BurstState = TimelineBurstState.Empty;
            DowntimeForecast = default;
        }
    }

    /// <summary>更新当前帧的阶段状态。</summary>
    public void SetPhaseState(TimelinePhaseState phaseState) => PhaseState = phaseState;

    /// <summary>更新当前帧的实时爆发状态。</summary>
    public void SetBurstState(TimelineBurstState burstState) => BurstState = burstState;

    /// <summary>更新当前帧的停手预测快照。</summary>
    public void SetDowntimeForecast(TimelineDowntimeForecast forecast) => DowntimeForecast = forecast;

    /// <summary>按指定界面语言解析当前阶段展示名（优先 <c>phase.GetDisplayName(lang)</c>，缺失时回退阶段 id）。</summary>
    public string? GetCurrentPhaseDisplayName(string? lang)
    {
        var phaseId = PhaseState.PhaseId;
        if (string.IsNullOrWhiteSpace(phaseId))
            return null;

        var phases = Current?.PhaseGraph?.Phases;
        if (phases is not null)
        {
            for (var i = 0; i < phases.Count; i++)
            {
                if (string.Equals(phases[i].Id, phaseId, StringComparison.Ordinal))
                {
                    var display = phases[i].GetDisplayName(lang);
                    return string.IsNullOrWhiteSpace(display) ? phaseId : display;
                }
            }
        }

        return phaseId;
    }
}
