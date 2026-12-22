using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.CombatRoutine;

/// <summary>
/// 宿主时间轴层的血量阈值退场停手预测：当前阶段若以 <c>hp-below</c>（+ <c>targetable-changed</c> 或 <c>time</c>）
/// 退场、且目标阶段入口即声明停手窗，则按 Boss 血量斜率估算跌破阈值并转入停手窗的绝对时刻。
/// 只读发布，不参与阶段切换、阶段钟校准或实际停手判定。
/// </summary>
internal sealed class TimelineDowntimeForecaster
{
    private const long SampleIntervalMs = 250;
    private const long SampleWindowMs = 6_000;
    private const long SlopeMinSpanMs = 1_200;
    private const long EtaCapMs = 8_000;
    private const long TargetDowntimeMaxOffsetMs = 5_000;
    private const int SampleCapacity = 32;

    private readonly long[] _sampleAtMs = new long[SampleCapacity];
    private readonly float[] _sampleHpPercent = new float[SampleCapacity];
    private int _sampleCount;
    private long _lastSampleAtMs = long.MinValue;
    private string? _phaseId;
    private int _transitionCount = -1;
    private bool _edgeResolved;
    private bool _edgeFound;
    private uint _entityDataId;
    private uint _entityNameId;
    private float _hpThresholdPercent;
    private long _downtimeOffsetMs;
    private long _timeGateMs;
    private TimelineWindowFlags _targetWindowFlags;
    private string? _targetPhaseId;

    /// <summary>最近一次 <see cref="Observe"/> 得到的预测快照；无预测时为默认值。</summary>
    public TimelineDowntimeForecast Current { get; private set; }

    /// <summary>清空样本、退场边缓存与预测。</summary>
    public void Reset()
    {
        _sampleCount = 0;
        _lastSampleAtMs = long.MinValue;
        _phaseId = null;
        _transitionCount = -1;
        _edgeResolved = false;
        _edgeFound = false;
        _entityDataId = 0;
        _entityNameId = 0;
        _hpThresholdPercent = 0f;
        _downtimeOffsetMs = 0;
        _timeGateMs = 0;
        _targetWindowFlags = TimelineWindowFlags.None;
        _targetPhaseId = null;
        Current = default;
    }

    /// <summary>用当前帧事实推进预测；同一帧内重复调用返回同一结果。</summary>
    public TimelineDowntimeForecast Observe(in CombatFrame frame, TimelineSchedule? schedule, TimelinePhaseState phaseState)
    {
        var phaseId = phaseState.PhaseId;
        if (string.IsNullOrEmpty(phaseId) || schedule?.PhaseGraph is not { } graph)
        {
            if (_phaseId is not null || Current.IsValid)
                Reset();
            return Current;
        }

        if (!string.Equals(phaseId, _phaseId, StringComparison.Ordinal) || phaseState.TransitionCount != _transitionCount)
        {
            _sampleCount = 0;
            _lastSampleAtMs = long.MinValue;
            Current = default;
            _phaseId = phaseId;
            _transitionCount = phaseState.TransitionCount;
            _edgeResolved = false;
        }

        if (!_edgeResolved)
            ResolveEdge(graph, phaseId);

        if (!_edgeFound
            || frame.Encounter.InCombat != true
            || frame.Encounter.CombatElapsedMs is not { } nowMs
            || nowMs < 0)
        {
            Current = default;
            return Current;
        }

        if (!TryReadTargetEntity(in frame, out var hpPercent, out var targetable))
        {
            Current = default;
            return Current;
        }

        var gateRemainingMs = _timeGateMs > 0 ? Math.Max(0L, _timeGateMs - phaseState.PhaseElapsedMs) : 0L;
        if (targetable == false)
        {
            // 高血量时的局中不可选中（转场机制、双目标上天等）不是退场信号：不发布预测，也不写入斜率样本。
            if (hpPercent > _hpThresholdPercent)
            {
                Current = default;
                return Current;
            }

            if (gateRemainingMs > EtaCapMs - _downtimeOffsetMs)
            {
                Current = default;
                return Current;
            }

            SetForecast(nowMs + Math.Max(1, gateRemainingMs + _downtimeOffsetMs));
            return Current;
        }

        if (nowMs == _lastSampleAtMs && _sampleCount > 0)
            return Current;

        AppendSample(nowMs, hpPercent);
        UpdatePrediction(nowMs, hpPercent, gateRemainingMs);
        return Current;
    }

    private void SetForecast(long downtimeAtMs)
    {
        Current = new TimelineDowntimeForecast
        {
            IsValid = true,
            DowntimeAtMs = downtimeAtMs,
            WindowFlags = _targetWindowFlags,
            Source = TimelineDowntimeForecastSource.HpThreshold,
            TargetPhaseId = _targetPhaseId,
        };
    }

    private void ResolveEdge(TimelinePhaseGraph graph, string phaseId)
    {
        _edgeResolved = true;
        _edgeFound = false;

        var current = FindPhase(graph, phaseId);
        if (current is null)
            return;

        // 与阶段状态机同口径：取优先级最高的血量退场边，再看它的目标阶段是否入口即停手。
        TimelinePhaseTransition? best = null;
        TimelinePhaseTrigger? bestHp = null;
        var bestPriority = int.MinValue;
        var transitions = current.Transitions;
        for (var t = 0; t < transitions.Count; t++)
        {
            var transition = transitions[t];
            if (best is not null && transition.Priority <= bestPriority)
                continue;

            var hp = FindHpThresholdTrigger(transition.Trigger);
            if (hp is null)
                continue;

            best = transition;
            bestHp = hp;
            bestPriority = transition.Priority;
        }

        if (best is null || bestHp is null)
            return;

        var target = FindPhase(graph, best.TargetPhaseId);
        if (target is null
            || !TryGetEarliestDowntimeWindow(target, out var offsetMs, out var durationMs, out var flags))
        {
            return;
        }

        // 备用锚点会带着目标阶段已流逝的 entryOffset 入场：停手窗已整体错过的边不参与预测。
        if (best.EntryOffsetMs >= offsetMs + durationMs)
            return;
        var effectiveOffsetMs = Math.Max(0L, offsetMs - best.EntryOffsetMs);
        if (effectiveOffsetMs > TargetDowntimeMaxOffsetMs)
            return;

        _edgeFound = true;
        _entityDataId = bestHp.EntityDataId ?? 0;
        _entityNameId = bestHp.BnpcNameId ?? 0;
        _hpThresholdPercent = bestHp.HpPercent;
        _downtimeOffsetMs = effectiveOffsetMs;
        _timeGateMs = FindTimeGateMs(best.Trigger);
        _targetWindowFlags = flags;
        _targetPhaseId = best.TargetPhaseId;
    }

    private static TimelinePhase? FindPhase(TimelinePhaseGraph graph, string? phaseId)
    {
        if (string.IsNullOrEmpty(phaseId))
            return null;
        var phases = graph.Phases;
        for (var i = 0; i < phases.Count; i++)
        {
            if (string.Equals(phases[i].Id, phaseId, StringComparison.Ordinal))
                return phases[i];
        }
        return null;
    }

    private static TimelinePhaseTrigger? FindHpThresholdTrigger(TimelinePhaseTrigger trigger)
    {
        if (trigger.Kind == TimelinePhaseTriggerKind.HpBelow)
        {
            return trigger.EntityDataId is null && trigger.BnpcNameId is null ? null : trigger;
        }

        if (trigger.Kind != TimelinePhaseTriggerKind.All)
            return null;

        var children = trigger.Children;
        for (var i = 0; i < children.Count; i++)
        {
            var child = FindHpThresholdTrigger(children[i]);
            if (child is not null)
                return child;
        }

        return null;
    }

    private static long FindTimeGateMs(TimelinePhaseTrigger trigger)
    {
        if (trigger.Kind == TimelinePhaseTriggerKind.Time)
            return trigger.AtMs;
        if (trigger.Kind != TimelinePhaseTriggerKind.All)
            return 0;

        var max = 0L;
        var children = trigger.Children;
        for (var i = 0; i < children.Count; i++)
        {
            var atMs = FindTimeGateMs(children[i]);
            if (atMs > max)
                max = atMs;
        }

        return max;
    }

    private static bool TryGetEarliestDowntimeWindow(
        TimelinePhase phase, out long offsetMs, out long durationMs, out TimelineWindowFlags flags)
    {
        const TimelineWindowFlags downtimeMask =
            TimelineWindowFlags.Untargetable | TimelineWindowFlags.Invulnerable | TimelineWindowFlags.ActionLocked;

        offsetMs = long.MaxValue;
        durationMs = 0;
        flags = TimelineWindowFlags.None;
        var windows = phase.Windows;
        for (var i = 0; i < windows.Count; i++)
        {
            var window = windows[i];
            if (window.TargetId is not null)
                continue;

            var windowFlags = window.Window;
            if ((windowFlags & TimelineWindowFlags.PlayerDead) != 0)
                windowFlags = (windowFlags & ~TimelineWindowFlags.PlayerDead) | TimelineWindowFlags.ActionLocked;
            if ((windowFlags & downtimeMask) == 0 || window.OffsetMs >= offsetMs)
                continue;

            offsetMs = window.OffsetMs;
            durationMs = window.DurationMs;
            flags = windowFlags & downtimeMask;
        }

        return offsetMs != long.MaxValue;
    }

    private bool TryReadTargetEntity(in CombatFrame frame, out float hpPercent, out bool? targetable)
    {
        hpPercent = 0f;
        targetable = null;
        var found = false;
        var entities = frame.Entities.Span;
        for (var i = 0; i < entities.Length; i++)
        {
            ref readonly var entity = ref entities[i];
            if (entity.IsDead == true
                || entity.CurrentHp is not { } currentHp
                || entity.MaxHp is not (> 0 and var maxHp))
            {
                continue;
            }

            if (_entityDataId != 0)
            {
                if (entity.DataId != _entityDataId)
                    continue;
            }
            else if (_entityNameId != 0)
            {
                if (entity.BattleNpcNameId != _entityNameId)
                    continue;
            }
            else if (entity.IsBoss != true)
            {
                continue;
            }

            var percent = (float)(currentHp * 100.0 / maxHp);
            if (found && percent >= hpPercent)
                continue;

            found = true;
            hpPercent = percent;
            targetable = entity.IsTargetable;
        }

        return found;
    }

    private void AppendSample(long nowMs, float hpPercent)
    {
        if (_sampleCount > 0 && nowMs < _lastSampleAtMs)
            _sampleCount = 0;

        if (_sampleCount > 0 && nowMs - _lastSampleAtMs < SampleIntervalMs)
            return;

        var drop = 0;
        while (drop < _sampleCount && nowMs - _sampleAtMs[drop] > SampleWindowMs)
            drop++;
        if (drop > 0)
        {
            Array.Copy(_sampleAtMs, drop, _sampleAtMs, 0, _sampleCount - drop);
            Array.Copy(_sampleHpPercent, drop, _sampleHpPercent, 0, _sampleCount - drop);
            _sampleCount -= drop;
        }

        if (_sampleCount >= SampleCapacity)
        {
            Array.Copy(_sampleAtMs, 1, _sampleAtMs, 0, SampleCapacity - 1);
            Array.Copy(_sampleHpPercent, 1, _sampleHpPercent, 0, SampleCapacity - 1);
            _sampleCount = SampleCapacity - 1;
        }

        _sampleAtMs[_sampleCount] = nowMs;
        _sampleHpPercent[_sampleCount] = hpPercent;
        _sampleCount++;
        _lastSampleAtMs = nowMs;
    }

    private void UpdatePrediction(long nowMs, float hpPercent, long gateRemainingMs)
    {
        if (hpPercent <= _hpThresholdPercent)
        {
            if (gateRemainingMs > EtaCapMs - _downtimeOffsetMs)
            {
                Current = default;
                return;
            }

            // 转场在 max(hpEta, gateRemainingMs) 发生，目标停手窗在此之后再偏移 entryOffset 后的剩余延迟。
            SetForecast(nowMs + Math.Max(1, gateRemainingMs + _downtimeOffsetMs));
            return;
        }

        // 最小二乘拟合窗口内的血量斜率：避免单帧大伤害跳变或端点采样时机造成的斜率抖动。
        var count = _sampleCount;
        if (count < 2 || nowMs - _sampleAtMs[0] < SlopeMinSpanMs)
        {
            Current = default;
            return;
        }

        double sumX = 0, sumY = 0;
        for (var i = 0; i < count; i++)
        {
            sumX += _sampleAtMs[i] - nowMs;
            sumY += _sampleHpPercent[i];
        }

        var meanX = sumX / count;
        var meanY = sumY / count;
        double sumXX = 0, sumXY = 0;
        for (var i = 0; i < count; i++)
        {
            var dx = (_sampleAtMs[i] - nowMs) - meanX;
            var dy = _sampleHpPercent[i] - meanY;
            sumXX += dx * dx;
            sumXY += dx * dy;
        }

        if (sumXX <= 0)
        {
            Current = default;
            return;
        }

        var slopePerMs = sumXY / sumXX;
        if (slopePerMs >= 0)
        {
            Current = default;
            return;
        }

        var remaining = hpPercent - _hpThresholdPercent;
        var rawHpEtaMs = remaining / -slopePerMs;
        if (!double.IsFinite(rawHpEtaMs) || rawHpEtaMs > EtaCapMs)
        {
            Current = default;
            return;
        }

        var etaMs = Math.Max(Math.Ceiling(rawHpEtaMs), (double)gateRemainingMs) + _downtimeOffsetMs;
        if (!double.IsFinite(etaMs) || etaMs > EtaCapMs)
        {
            Current = default;
            return;
        }

        SetForecast(nowMs + Math.Max(1, (long)etaMs));
    }
}
