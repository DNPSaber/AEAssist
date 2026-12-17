using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Astrologian.AstrologianJobFacts;

namespace AEAssist.ACR.AstrologianAI;

/// <summary>占星术士跨帧追踪器的只读值快照，供纯求值阶段零可变写入地读取。</summary>
internal readonly record struct AstrologianTrackerSnapshot(
    long LastObservedSampledAtMs,
    long? StationarySinceMs,
    long CombatStartSampledAtMs,
    long? GiantRemainingMs,
    BurstAnchorTracker BurstAnchor)
{
    private const long TrashStandstillMs = 1_500;
    private const long NeverMs = long.MinValue;

    /// <summary>小怪波次是否尚未站定足够时长（需要暂缓落星）。</summary>
    public bool WaitOnTrash =>
        StationarySinceMs is not { } since || LastObservedSampledAtMs - since < TrashStandstillMs;

    /// <summary>计算当前时间轴推进毫秒数。</summary>
    public long TimelineNowMs(ICombatFrame frame)
    {
        if (frame.Encounter.InCombat != true)
            return 0;

        if (frame.Encounter.CombatElapsedMs is { } elapsed)
            return Math.Max(0, elapsed);

        return CombatStartSampledAtMs == NeverMs
            ? 0
            : Math.Max(0, frame.Header.SampledAtMs - CombatStartSampledAtMs);
    }

    /// <summary>读取当前帧的相对爆发时钟。</summary>
    public BurstRelativeClock ReadBurstClock(
        ICombatFrame frame,
        AcrTimelineView? timeline,
        long timelineNowMs,
        long activeRaidRemainingMs,
        long? raidExpectedInMs,
        bool ownAnchorActive,
        long? ownCycleCooldownRemainingMs = null) =>
        BurstAnchor.Read(
            frame,
            timeline,
            timelineNowMs,
            activeRaidRemainingMs,
            raidExpectedInMs,
            ownAnchorActive,
            ownCycleCooldownRemainingMs);
}

/// <summary>
/// 占星术士跨帧运行态追踪器：由 <see cref="Observe"/> 维护站立静止计时、入战采样基准、相对爆发锚点与地星连续计时，
/// 向求值阶段提供不可变值快照。
/// </summary>
internal sealed class AstrologianTracker
{
    private const long NeverMs = long.MinValue;

    private long _lastObservedSampledAtMs = NeverMs;
    private long? _stationarySinceMs;
    private long _combatStartSampledAtMs = NeverMs;
    private BurstAnchorTracker _burstAnchor;

    // 真机 1224 和 1248 各 10 秒。只有实测到长于 10 秒的连续状态时，才兼容模拟器的单段 20 秒计时。
    private bool _combinedStarTimer;
    private long? _giantRemainingMs;

    /// <summary>重置所有跨帧追踪状态。</summary>
    public void Reset()
    {
        _lastObservedSampledAtMs = NeverMs;
        _stationarySinceMs = null;
        _combatStartSampledAtMs = NeverMs;
        _burstAnchor.Reset();
        _combinedStarTimer = false;
        _giantRemainingMs = null;
    }

    /// <summary>在每帧更新时观测站立时长、战斗起止、相对爆发锚点与地星连续计时；同帧采样重复调用时返回 <c>false</c>。</summary>
    public bool Observe(ICombatFrame frame, AcrTimelineView? timeline = null)
    {
        var sampledAtMs = frame.Header.SampledAtMs;
        if (_lastObservedSampledAtMs == sampledAtMs)
            return false;

        // 只跟踪玩家自身，切换目标不影响计时。移动、死亡或无法确认静止时重新计时。
        if (frame.Player.IsMoving != false || frame.Player.IsDead == true)
            _stationarySinceMs = null;
        else if (_stationarySinceMs is null || sampledAtMs < _lastObservedSampledAtMs)
            _stationarySinceMs = sampledAtMs;

        _lastObservedSampledAtMs = sampledAtMs;
        if (frame.Encounter.InCombat == true)
        {
            if (_combatStartSampledAtMs == NeverMs)
                _combatStartSampledAtMs = sampledAtMs;

            var divinationActive = FrameQuery.OwnedStatusRemaining(frame, frame.Player.ObjectId, DivinationStatus) is > 0;
            var targetId = TargetQuery.TryAttackTarget(frame, out var attackTarget, out _, AttackRange)
                ? attackTarget.ObjectId
                : frame.CurrentTarget.ObjectId;
            var raidBuffActive = RaidBuffQuery.ActiveRemainingMs(frame, targetId, excludePlayerSource: true) > 0;
            _burstAnchor.Observe(frame, divinationActive || raidBuffActive);
        }
        else
        {
            _combatStartSampledAtMs = NeverMs;
            _burstAnchor.Observe(frame, false);
        }

        var earthly = FrameQuery.OwnedStatusRemaining(frame, frame.Player.ObjectId, EarthlyDominanceStatus);
        _combinedStarTimer = earthly > EarthlyDominanceDurationMs || (_combinedStarTimer && earthly > 0);
        _giantRemainingMs = FrameQuery.OwnedStatusRemaining(frame, frame.Player.ObjectId, GiantDominanceStatus)
            ?? (_combinedStarTimer && earthly <= GiantDominanceDurationMs ? earthly : null);
        return true;
    }

    /// <summary>采集当前帧只读追踪器快照（纯函数，不修改任何内部状态）。</summary>
    public AstrologianTrackerSnapshot CaptureSnapshot() =>
        new(_lastObservedSampledAtMs, _stationarySinceMs, _combatStartSampledAtMs, _giantRemainingMs, _burstAnchor);
}
