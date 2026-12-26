using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.Di;

namespace AEAssist4.CombatRoutine;

/// <summary>
/// 时间轴与全局真北规划器之间的零分配近战身位与真北引导叶节点通道（单线程、无构造依赖，避免宿主 DI 循环依赖）。
/// </summary>
[Service(typeof(ITimelinePositionalGuidanceChannel))]
public sealed class TimelinePositionalGuidanceChannel : ITimelinePositionalGuidanceChannel
{
    private readonly TimelinePositionalLockWindow[] _lockWindows = new TimelinePositionalLockWindow[TimelinePositionalGuidanceSnapshot.MaxLockWindows];
    private readonly TimelineTrueNorthReservation[] _reservations = new TimelineTrueNorthReservation[TimelinePositionalGuidanceSnapshot.MaxReservations];
    private int _lockWindowCount;
    private int _reservationCount;
    private TimelineTrueNorthPolicy _policy;
    private long _policyExpiresAtMs;
    private bool _policyPhaseBound;

    /// <inheritdoc />
    public bool ClearedByCircuitBreaker { get; private set; }

    /// <inheritdoc />
    public long LastWrittenAtMs { get; private set; } = long.MinValue;

    /// <inheritdoc />
    public long RunGeneration { get; private set; }

    /// <inheritdoc />
    public void ReserveTrueNorth(in TimelineTrueNorthReservation reservation, long nowMs, long runGeneration)
    {
        if (!reservation.IsActive)
            return;

        LastWrittenAtMs = nowMs;
        RunGeneration = runGeneration;
        ClearedByCircuitBreaker = false;

        // 相同截止时刻与阶段绑定属性的保留项原地更新，避免重复占槽。
        for (var i = 0; i < _reservationCount; i++)
        {
            if (_reservations[i].UntilPhaseOffsetMs == reservation.UntilPhaseOffsetMs
                && _reservations[i].PhaseBound == reservation.PhaseBound)
            {
                _reservations[i] = reservation;
                return;
            }
        }

        if (_reservationCount < _reservations.Length)
        {
            _reservations[_reservationCount++] = reservation;
            return;
        }

        // 容量满时淘汰优先级最低（同优先级则淘汰截止最早）的一条。
        var evictIdx = 0;
        for (var i = 1; i < _reservationCount; i++)
        {
            if (_reservations[i].PriorityPotency < _reservations[evictIdx].PriorityPotency
                || (_reservations[i].PriorityPotency == _reservations[evictIdx].PriorityPotency
                    && _reservations[i].UntilPhaseOffsetMs < _reservations[evictIdx].UntilPhaseOffsetMs))
            {
                evictIdx = i;
            }
        }

        _reservations[evictIdx] = reservation;
    }

    /// <inheritdoc />
    public void PlanTrueNorthWindow(in TimelinePositionalLockWindow window, long nowMs, long runGeneration)
    {
        if (!window.IsActive)
            return;

        LastWrittenAtMs = nowMs;
        RunGeneration = runGeneration;
        ClearedByCircuitBreaker = false;

        // 相同起始偏移与锁定模式的窗口原地更新。
        for (var i = 0; i < _lockWindowCount; i++)
        {
            if (_lockWindows[i].StartPhaseOffsetMs == window.StartPhaseOffsetMs
                && _lockWindows[i].Mode == window.Mode
                && _lockWindows[i].PhaseBound == window.PhaseBound)
            {
                _lockWindows[i] = window;
                return;
            }
        }

        if (_lockWindowCount < _lockWindows.Length)
        {
            _lockWindows[_lockWindowCount++] = window;
            return;
        }

        // 容量满时淘汰最早结束的一条。
        var evictIdx = 0;
        for (var i = 1; i < _lockWindowCount; i++)
        {
            if (_lockWindows[i].EndPhaseOffsetMs < _lockWindows[evictIdx].EndPhaseOffsetMs)
                evictIdx = i;
        }

        _lockWindows[evictIdx] = window;
    }

    /// <inheritdoc />
    public void SetTrueNorthPolicy(TimelineTrueNorthPolicy mode, long expiresAtMs, bool phaseBound, long nowMs, long runGeneration)
    {
        if (!Enum.IsDefined(mode))
            return;

        _policy = mode;
        _policyExpiresAtMs = mode == TimelineTrueNorthPolicy.Default ? 0L : expiresAtMs;
        _policyPhaseBound = phaseBound;
        LastWrittenAtMs = nowMs;
        RunGeneration = runGeneration;
        ClearedByCircuitBreaker = false;
    }

    /// <inheritdoc />
    public TimelinePositionalGuidanceSnapshot GetSnapshot(long nowMs)
    {
        var activePolicy = _policy;
        var activeExpires = _policyExpiresAtMs;
        var activePhaseBound = _policyPhaseBound;
        if (activePolicy != TimelineTrueNorthPolicy.Default && activeExpires > 0L && nowMs >= activeExpires)
        {
            _policy = TimelineTrueNorthPolicy.Default;
            _policyExpiresAtMs = 0L;
            _policyPhaseBound = false;
            activePolicy = TimelineTrueNorthPolicy.Default;
            activeExpires = 0L;
            activePhaseBound = false;
        }

        return TimelinePositionalGuidanceSnapshot.Create(
            activePolicy,
            activeExpires,
            activePhaseBound,
            RunGeneration,
            _lockWindows.AsSpan(0, _lockWindowCount),
            _reservations.AsSpan(0, _reservationCount));
    }

    /// <inheritdoc />
    public void OnPhaseChanged(int transitionCount = 0)
    {
        _ = transitionCount;
        ClearPhaseBound();
    }

    /// <inheritdoc />
    public void ClearPhaseBound()
    {
        if (_policyPhaseBound)
        {
            _policy = TimelineTrueNorthPolicy.Default;
            _policyExpiresAtMs = 0L;
            _policyPhaseBound = false;
        }

        var writeLocks = 0;
        for (var i = 0; i < _lockWindowCount; i++)
        {
            if (!_lockWindows[i].PhaseBound)
                _lockWindows[writeLocks++] = _lockWindows[i];
        }
        if (writeLocks < _lockWindowCount)
            Array.Clear(_lockWindows, writeLocks, _lockWindowCount - writeLocks);
        _lockWindowCount = writeLocks;

        var writeRes = 0;
        for (var i = 0; i < _reservationCount; i++)
        {
            if (!_reservations[i].PhaseBound)
                _reservations[writeRes++] = _reservations[i];
        }
        if (writeRes < _reservationCount)
            Array.Clear(_reservations, writeRes, _reservationCount - writeRes);
        _reservationCount = writeRes;
    }

    /// <inheritdoc />
    public void ResetRun(bool clearedByCircuitBreaker = false)
    {
        if (_lockWindowCount > 0)
            Array.Clear(_lockWindows, 0, _lockWindowCount);
        _lockWindowCount = 0;

        if (_reservationCount > 0)
            Array.Clear(_reservations, 0, _reservationCount);
        _reservationCount = 0;

        _policy = TimelineTrueNorthPolicy.Default;
        _policyExpiresAtMs = 0L;
        _policyPhaseBound = false;
        LastWrittenAtMs = long.MinValue;
        RunGeneration = 0L;
        ClearedByCircuitBreaker = clearedByCircuitBreaker;
    }
}
