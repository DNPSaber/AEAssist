using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.ACR.Common;

/// <summary>
/// 自身核心爆发节拍只读快照（零堆分配）：仅基于自身大招/长周期爆发状态采样，不被队友时间漂移污染。
/// </summary>
public readonly record struct SelfBurstCadenceSnapshot(
    bool HasOwnBurst,
    long LastOwnBurstSampledAtMs,
    int OwnBurstCount)
{
    /// <summary>计算距离最近一次观测到自身核心爆发开启的经过毫秒数（未观测时返回 null）。</summary>
    public long? SinceLastOwnBurstMs(ICombatFrame frame) =>
        HasOwnBurst
            ? Math.Max(0L, frame.Header.SampledAtMs - LastOwnBurstSampledAtMs)
            : null;

    /// <summary>对于 60 秒主轴职业（如战士/骑士），下一次开启的 60 秒核心爆发是否落在双数分钟大爆发轮（第 1、3、5... 次）。</summary>
    public bool IsNextBurstMajorFor60sJob => (OwnBurstCount & 1) == 0;

    /// <summary>对于 60 秒主轴职业，当前正在进行的 60 秒核心爆发是否处于双数分钟大爆发轮（第 1、3、5... 次，含首次未观测占位）。</summary>
    public bool IsCurrentBurstMajorFor60sJob => OwnBurstCount == 0 || (OwnBurstCount & 1) == 1;

    /// <summary>
    /// 计算 60 秒主轴职业距离下一次双数分钟大爆发轮开启的剩余毫秒数；
    /// 当前正处于大爆发轮中时返回 0；奇数轮小爆发之后会加上下一个 60 秒周期。
    /// </summary>
    public long? UntilNextMajorBurstMsFor60sJob(long? own60sCdRemainingMs, bool inOwn60sBurstNow)
    {
        if (inOwn60sBurstNow && IsCurrentBurstMajorFor60sJob)
            return 0L;

        if (own60sCdRemainingMs is not { } cd || cd < 0 || cd == long.MaxValue)
            return null;

        return IsNextBurstMajorFor60sJob ? cd : cd + (RaidBuffQuery.CycleMs / 2L);
    }
}

/// <summary>
/// 自身核心爆发节拍追踪器（零堆分配标量结构体）：
/// 在自身核心爆发技能开启的上升沿按不应期记录起手时刻与累计次数，脱战自动清零。
/// </summary>
public struct SelfBurstCadenceTracker
{
    private bool _hasOwnBurst;
    private long _lastOwnBurstSampledAtMs;
    private int _ownBurstCount;
    private bool _wasOwnBurstActive;

    /// <summary>采集当前帧只读节拍快照（零堆分配）。</summary>
    public readonly SelfBurstCadenceSnapshot Snapshot => new(
        _hasOwnBurst,
        _lastOwnBurstSampledAtMs,
        _ownBurstCount);

    /// <summary>重置所有自身爆发节拍状态。</summary>
    public void Reset()
    {
        _hasOwnBurst = false;
        _lastOwnBurstSampledAtMs = 0L;
        _ownBurstCount = 0;
        _wasOwnBurstActive = false;
    }

    /// <summary>
    /// 在每帧观测自身核心爆发是否处于激活态；脱战时清零，入战后仅在自身爆发上升沿且超过不应期时递增计数并重锚时刻。
    /// </summary>
    public void ObserveOwnBurst(ICombatFrame frame, bool ownBurstActive, long refractoryMs = 30_000)
    {
        if (frame.Encounter.InCombat != true)
        {
            Reset();
            return;
        }

        if (ownBurstActive)
        {
            if (!_wasOwnBurstActive
                && (!_hasOwnBurst || frame.Header.SampledAtMs - _lastOwnBurstSampledAtMs >= refractoryMs))
            {
                _hasOwnBurst = true;
                _lastOwnBurstSampledAtMs = frame.Header.SampledAtMs;
                _ownBurstCount++;
            }

            _wasOwnBurstActive = true;
        }
        else
        {
            _wasOwnBurstActive = false;
        }
    }
}
