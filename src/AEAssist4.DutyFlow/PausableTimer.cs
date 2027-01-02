namespace AEAssist4.DutyFlow;

/// <summary>
/// 纯值类型可暂停单调计时器（零墙钟依赖、零堆分配）：
/// 未运行时起始时间戳为 <see cref="float.NegativeInfinity"/>；暂停期间按帧累积偏移量，避免过场/切图/战斗保持污染超时判定。
/// </summary>
internal struct PausableTimer
{
    private float _startSec = float.NegativeInfinity;
    private float _lastPauseTickSec = float.NegativeInfinity;

    /// <summary>构造未启动的计时器。</summary>
    public PausableTimer() { }

    /// <summary>未启动计时器实例。</summary>
    public static PausableTimer Inactive => new();

    /// <summary>当前是否正在运行（已启动且未重置）。</summary>
    public readonly bool IsRunning => !float.IsNegativeInfinity(_startSec) && float.IsFinite(_startSec);

    /// <summary>当前是否处于暂停累积态。</summary>
    public readonly bool IsPaused => !float.IsNegativeInfinity(_lastPauseTickSec) && float.IsFinite(_lastPauseTickSec);

    /// <summary>在指定逻辑时刻启动或重启计时器，同时清除暂停标记。</summary>
    public void Start(float nowSec)
    {
        _startSec = float.IsFinite(nowSec) ? nowSec : float.NegativeInfinity;
        _lastPauseTickSec = float.NegativeInfinity;
    }

    /// <summary>仅在未运行时于指定逻辑时刻启动计时器。</summary>
    public void StartIfNotRunning(float nowSec)
    {
        if (!IsRunning)
            Start(nowSec);
    }

    /// <summary>重置计时器至未运行且未暂停状态。</summary>
    public void Reset()
    {
        _startSec = float.NegativeInfinity;
        _lastPauseTickSec = float.NegativeInfinity;
    }

    /// <summary>将运行中的起始时刻与暂停锚点整体正向平移 <paramref name="deltaSec"/> 秒。</summary>
    public void Shift(float deltaSec)
    {
        if (deltaSec <= 0f || !float.IsFinite(deltaSec))
            return;

        if (!float.IsNegativeInfinity(_startSec) && float.IsFinite(_startSec))
            _startSec += deltaSec;

        if (!float.IsNegativeInfinity(_lastPauseTickSec) && float.IsFinite(_lastPauseTickSec))
            _lastPauseTickSec += deltaSec;
    }

    /// <summary>
    /// 在暂停帧累积暂停时长：若已有有限暂停锚点且 <paramref name="nowSec"/> 递增，
    /// 则将运行中的起始时刻同步后移对应增量，并更新暂停锚点为 <paramref name="nowSec"/>。
    /// </summary>
    public void AccumulatePause(float nowSec)
    {
        if (!IsRunning || !float.IsFinite(nowSec))
            return;

        if (IsPaused)
        {
            if (nowSec > _lastPauseTickSec)
            {
                _startSec += nowSec - _lastPauseTickSec;
                _lastPauseTickSec = nowSec;
            }
            return;
        }

        _lastPauseTickSec = nowSec;
    }

    /// <summary>退出暂停态，清除暂停锚点（不改变已平移后的起始时刻）。</summary>
    public void Resume()
    {
        _lastPauseTickSec = float.NegativeInfinity;
    }

    /// <summary>返回自启动以来扣除已暂停时间后的经过秒数；未运行时返回 <c>0f</c>。</summary>
    public readonly float Elapsed(float nowSec)
    {
        if (!IsRunning || !float.IsFinite(nowSec))
            return 0f;

        var evalNow = IsPaused ? _lastPauseTickSec : nowSec;
        return MathF.Max(0f, evalNow - _startSec);
    }

    /// <summary>判定当前是否正在运行且已累计达到或超过 <paramref name="durationSec"/> 秒。</summary>
    public readonly bool HasElapsed(float nowSec, float durationSec) =>
        IsRunning && Elapsed(nowSec) >= durationSec;
}
