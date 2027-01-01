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

    // Other timeline consumers may use the frozen phase. A live countdown needs a fresh observation.
    private bool _phaseObserved;
    internal TimelinePhaseState ObservedPhase => _phaseObserved ? PhaseState : default;
    internal void BeginFrame() => _phaseObserved = false;

    /// <summary>宿主按实时阶段与动态暂缓结算的爆发状态。</summary>
    public TimelineBurstState BurstState { get; private set; } = TimelineBurstState.Empty;

    /// <summary>宿主时间轴层对下一停手窗的预测快照。</summary>
    public TimelineDowntimeForecast DowntimeForecast { get; private set; }

    /// <summary>当前阶段/预报观测所属的 run 代次（ResetRun 递增）；未观测或换轴时为 0。</summary>
    public long RunGeneration { get; private set; }

    /// <summary>当前所选副本轴绑定的可选 forecast v1 注解；null 表示缺失/不适用/已隔离。</summary>
    public EncounterForecastAnnotation? ForecastAnnotation { get; private set; }

    /// <summary>伴随文件来源路径（隔离时用于诊断来源）。</summary>
    public string? ForecastSourcePath { get; private set; }

    /// <summary>注解隔离原因（格式/哈希/阶段/槽位/歧义）；null 表示未隔离。</summary>
    public string? ForecastIsolationReason { get; private set; }

    /// <summary>预报内容修订号（内容变化时递增，与帧/代次无关）。</summary>
    public long ForecastContentRevision { get; private set; }

    /// <summary>发布一份新快照（换轴、加载失败、换 rotation 时都可以写 null）。</summary>
    public void Set(TimelineSchedule? schedule)
    {
        if (!ReferenceEquals(Current, schedule))
            _phaseObserved = false;
        Current = schedule;
        if (schedule is null)
        {
            RunGeneration = 0;
            PhaseState = default;
            BurstState = TimelineBurstState.Empty;
            DowntimeForecast = default;
            ClearForecastAnnotation();
        }
    }

    /// <summary>发布当前所选副本轴绑定的预报注解（同目录伴随文件）；内容变化有独立修订号，不改变 run/阶段代次。</summary>
    public void SetForecastAnnotation(
        EncounterForecastAnnotation? annotation,
        string? sourcePath,
        string? isolationReason,
        long contentRevision)
    {
        ForecastAnnotation = annotation;
        ForecastSourcePath = sourcePath;
        ForecastIsolationReason = isolationReason;
        ForecastContentRevision = contentRevision;
    }

    /// <summary>清除当前注解与隔离信息（换轴/加载失败/会话复位）；不让上一代注解黏在新轴上。</summary>
    public void ClearForecastAnnotation()
    {
        ForecastAnnotation = null;
        ForecastSourcePath = null;
        ForecastIsolationReason = null;
        ForecastContentRevision = 0;
    }

    /// <summary>
    /// 原子发布同一次阶段观测的 <c>(run, phaseState, forecast)</c>：一次写入后，选前选后的任何读者
    /// 看到的阶段代次、transitionCount、phaseId 与预报都来自同一份观测，不会出现新阶段配旧预报。
    /// </summary>
    public void PublishObservation(long runGeneration, TimelinePhaseState phaseState, TimelineDowntimeForecast forecast)
    {
        RunGeneration = runGeneration;
        SetPhaseState(phaseState);
        DowntimeForecast = forecast;
    }

    /// <summary>更新当前帧的阶段状态。</summary>
    public void SetPhaseState(TimelinePhaseState phaseState)
    {
        PhaseState = phaseState;
        _phaseObserved = true;
    }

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
