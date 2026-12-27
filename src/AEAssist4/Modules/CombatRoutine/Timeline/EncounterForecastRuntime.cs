using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.CombatRoutine;

/// <summary>会话代理读取只读预报/约束投影的宿主来源（B07 投影接线；未挂载时保持 B04 默认未启用语义）。</summary>
internal interface IEncounterForecastSource
{
    /// <summary>在当前回调栈上解析本帧预报与动作约束；只读，不提交动作/减伤，不修改帧字段。</summary>
    void ResolveDecisionForecast(ICombatFrame frame, long epoch, out EncounterForecastView forecast, out ActionConstraintView constraints);
}

/// <summary>
/// 预报投影运行时：按标量缓存键复用投影，31→30s 等预算边界到达 nextWakeAtMs 时即使无事件也重算；
/// 换 run、团灭、换轴或时钟回退清空会话缓存；每帧把现场来源与可选注解融合为同一投影。
/// </summary>
internal sealed class EncounterForecastRuntime
{
    private readonly EncounterForecastCache _cache = new();
    private long _lastNowMs = long.MinValue;
    private long _lastRunGeneration = -1;

    /// <summary>实际重建次数（测试/诊断）。</summary>
    public int BuildCount => _cache.BuildCount;

    /// <summary>缓存命中次数（测试/诊断）。</summary>
    public int HitCount => _cache.HitCount;

    /// <summary>清空会话缓存（换包/团灭/换轴/时钟回退）。</summary>
    public void Reset()
    {
        _cache.Invalidate();
        _lastNowMs = long.MinValue;
        _lastRunGeneration = -1;
    }

    /// <summary>解析本帧投影；只读且零堆分配于缓存命中路径。</summary>
    public void Resolve(
        ICombatFrame frame,
        TimelineSchedule? schedule,
        TimelinePhaseState phaseState,
        long runGeneration,
        TimelineDowntimeForecast downtimeForecast,
        EncounterForecastAnnotation? annotation,
        long contentRevision,
        out EncounterForecastView forecast,
        out ActionConstraintView constraints,
        IReadOnlyDictionary<string, ulong>? targetKeys = null,
        IReadOnlyDictionary<string, ulong>? anchorKeys = null,
        string? dutyKey = null)
    {
        ArgumentNullException.ThrowIfNull(frame);
        var nowMs = frame.Header.SampledAtMs;
        if (schedule is null)
        {
            // 无时间轴（无轴副本/换轴/团灭后清空）：不沿用上一代投影。
            Reset();
            forecast = default;
            constraints = default;
            return;
        }

        if (nowMs < _lastNowMs || runGeneration != _lastRunGeneration)
            Reset();
        _lastNowMs = nowMs;
        _lastRunGeneration = runGeneration;

        var targetId = frame.CurrentTarget.ObjectId ?? 0;
        var partySlot = frame.Player.PartyPosition;
        var resourceSignature = ComputeResourceSignature(frame);
        if (_cache.TryGet(contentRevision, runGeneration, phaseState.TransitionCount, targetId, partySlot, resourceSignature, nowMs, out var cached))
        {
            forecast = cached.View;
            constraints = cached.Constraints;
            return;
        }

        var input = EncounterForecastSourceCollector.Collect(
            frame,
            schedule,
            phaseState,
            runGeneration,
            downtimeForecast,
            annotation,
            contentRevision,
            dutyKey,
            targetKeys,
            anchorKeys);
        var projection = EncounterForecastProjector.Project(in input);
        _cache.Store(contentRevision, runGeneration, phaseState.TransitionCount, targetId, partySlot, resourceSignature, in projection);
        forecast = projection.View;
        constraints = projection.Constraints;
    }

    /// <summary>资源状态标量：职业 + 当前 MP（首版只读标量；换技能资源会经内容修订/阶段代次或唤醒重算）。</summary>
    private static long ComputeResourceSignature(ICombatFrame frame)
    {
        var job = frame.Player.JobId is { } jobId ? (long)(int)jobId : 0L;
        var mp = frame.Player.CurrentMp is { } currentMp ? currentMp : 0u;
        return unchecked((long)(((ulong)mp << 32) ^ (ulong)job ^ (frame.JobGauge is null ? 0UL : 1UL)));
    }
}
