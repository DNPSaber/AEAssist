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
        if (schedule is null && annotation?.LiveCasts is null)
        {
            // No bound source remains after switching territories or unloading an axis.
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
        var resourceSignature = ComputeResourceSignature(frame, targetId, downtimeForecast, phaseState);
        if (_cache.TryGet(contentRevision, runGeneration, phaseState.TransitionCount, targetId, partySlot,
                resourceSignature, nowMs, out forecast, out constraints))
        {
            if (constraints.MaxStationaryMs is { } stationary)
            {
                var remaining = Math.Max(0, stationary - Math.Max(0, nowMs - forecast.SampledAtMs));
                constraints = constraints with
                {
                    MaxStationaryMs = remaining,
                    MaxCastTimeMs = Math.Min(remaining, constraints.MaxCastTimeMs ?? long.MaxValue)
                };
            }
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

    /// <summary>
    /// 缓存输入标量签名：除职业/MP/量谱外，合入 EncounterForecastSourceCollector.Collect 直接读取的现场输入，
    /// 避免 TTL 内 HoldCasts/目标可选中/世界提示/读条机动或 HP 退场预测变化时命中旧投影。
    /// </summary>
    private static long ComputeResourceSignature(
        ICombatFrame frame,
        ulong targetId,
        TimelineDowntimeForecast downtimeForecast,
        TimelinePhaseState phaseState)
    {
        const ulong FnvOffset = 14695981039346656037UL;
        const ulong FnvPrime = 1099511628211UL;

        var hash = FnvOffset;
        static void MixU64(ref ulong h, ulong value)
        {
            h ^= value;
            h *= FnvPrime;
        }
        static void MixNullableI64(ref ulong h, long? value)
        {
            MixU64(ref h, value.HasValue ? 1UL : 0UL);
            if (value.HasValue)
                MixU64(ref h, unchecked((ulong)value.Value));
        }

        MixU64(ref hash, frame.Player.JobId is { } jobId ? (ulong)(int)jobId : 0UL);
        MixU64(ref hash, frame.Player.CurrentMp ?? 0u);
        MixU64(ref hash, frame.JobGauge is null ? 0UL : 1UL);
        MixU64(ref hash, frame.HoldCasts ? 1UL : 0UL);

        // 当前目标实体的可选中与死亡状态（与 EncounterForecastSourceCollector 对 frame.Entities 的读取一致）。
        ulong targetFlags = 0UL;
        if (targetId != 0)
        {
            var entities = frame.Entities.Span;
            for (var i = 0; i < entities.Length; i++)
            {
                ref readonly var entity = ref entities[i];
                if (entity.ObjectId != targetId)
                    continue;
                targetFlags = 1UL
                    | (entity.IsTargetable == false ? 2UL : 0UL)
                    | (entity.IsDead == true ? 4UL : 0UL);
                break;
            }
        }
        MixU64(ref hash, targetFlags);
        MixU64(ref hash, frame.Header.TerritoryId);
        foreach (ref readonly var entity in frame.Entities.Span)
        {
            if (entity.IsCasting != true || entity.IsDead == true || entity.IsHostile == false
                || entity.IsHostile is null && entity.Category != CombatEntityCategory.Hostile
                || entity.CastActionId is not > 0 || entity.CastRemainingMs is not >= 0)
                continue;
            MixU64(ref hash, entity.ObjectId);
            MixU64(ref hash, entity.CastActionId.Value);
            MixU64(ref hash, unchecked((ulong)(frame.Header.SampledAtMs + entity.CastRemainingMs.Value)));
        }

        var hints = frame.WorldHints;
        MixU64(ref hash, hints.IsAvailable ? 1UL : 0UL);
        MixNullableI64(ref hash, hints.MaxCastTimeMs);
        MixNullableI64(ref hash, hints.MaxStationaryMs);
        MixNullableI64(ref hash, hints.NextDowntimeInMs);
        MixNullableI64(ref hash, hints.NextDowntimeEndInMs);
        MixU64(ref hash, (ulong)hints.ImminentSpecialMode);

        // Match the relative movement and targetability inputs consumed by the collector.
        var plan = hints.MovementPlan;
        MixU64(ref hash, plan.IsAvailable ? 1UL : 0UL);
        if (plan.IsAvailable)
        {
            MixU64(ref hash, (uint)Math.Clamp(plan.HorizonMs, 0, ForecastLimits.ShortHorizonMs));
            MixU64(ref hash, plan.CurrentlyUntargetable ? 1UL : 0UL);
            MixU64(ref hash, unchecked((ulong)plan.NextUntargetableInMs));
            if (plan.NextUntargetableInMs >= 0)
                MixU64(ref hash, (uint)Math.Max(0, plan.NextUntargetableDurationMs));

            var count = Math.Min((int)plan.SegmentCount, MovementPlanIntent.MaxSegments);
            MixU64(ref hash, (uint)count);
            for (var i = 0; i < count; i++)
            {
                var segment = plan.GetSegment(i);
                var start = Math.Max(0, segment.StartEarliestMs);
                var probability = segment.Probability > 0f ? Math.Min(1f, segment.Probability) : 1f;
                MixU64(ref hash, (uint)start);
                MixU64(ref hash, (uint)Math.Max(start, segment.DeadlineMs));
                MixU64(ref hash, BitConverter.SingleToUInt32Bits(segment.DistanceYalms));
                MixU64(ref hash, BitConverter.SingleToUInt32Bits(probability));
                MixU64(ref hash, segment.MaxSingleStopMs <= 0 ? 1UL : 0UL);
            }
        }

        var caster = hints.CasterMobility;
        MixU64(ref hash, caster.IsAvailable ? 1UL : 0UL);
        if (caster.IsAvailable)
        {
            MixU64(ref hash, caster.HasStochasticPrior ? 1UL : 0UL);
            MixU64(ref hash, unchecked((ulong)caster.TimeUntilMandatoryMoveMs));
            MixU64(ref hash, unchecked((ulong)caster.RequiredMoveDurationMs));
            MixU64(ref hash, (uint)BitConverter.SingleToInt32Bits(caster.RequiredMoveDistanceYalms));
            MixU64(ref hash, (uint)BitConverter.SingleToInt32Bits(caster.StochasticMoveProb));
            MixU64(ref hash, (uint)BitConverter.SingleToInt32Bits(caster.StochasticStationDwellProb));
            MixU64(ref hash, unchecked((ulong)caster.StochasticWindowHorizonMs));
            MixU64(ref hash, unchecked((ulong)caster.UpcomingMoveDeadlineMs));
        }

        MixU64(ref hash, downtimeForecast.IsValid ? 1UL : 0UL);
        if (downtimeForecast.IsValid)
        {
            MixU64(ref hash, unchecked((ulong)downtimeForecast.DowntimeAtMs));
            MixU64(ref hash, (ulong)(downtimeForecast.TargetPhaseId is { } tp ? StringComparer.Ordinal.GetHashCode(tp) : 0));
            var elapsed = frame.Encounter.CombatElapsedMs;
            MixU64(ref hash, elapsed is { } e && e >= 0 && downtimeForecast.DowntimeAtMs - e < ForecastLimits.ShortHorizonMs ? 1UL : 0UL);
        }

        return unchecked((long)hash);
    }
}
