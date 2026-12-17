using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Ninja.NinjaJobFacts;

namespace AEAssist.ACR.NinjaAI;

/// <summary>忍者结印目标忍术类型。</summary>
internal enum MudraGoal : byte
{
    None = 0,
    Fuma = 1,
    Raiton = 2,
    Katon = 3,
    Hyosho = 4,
    Goka = 5,
    Doton = 6,
    Suiton = 7
}

/// <summary>忍者跨帧追踪器只读快照：携带当前结印意图、上次倒计时剩余毫秒数、进战基准与相对爆发时钟（零堆分配）。</summary>
internal readonly record struct NinjaTrackerSnapshot(
    MudraGoal MudraGoal,
    long? LastPrePullCountdownMs,
    long CombatStartSampledAtMs,
    BurstAnchorTracker BurstAnchor)
{
    /// <summary>计算当前时间轴参考时刻（毫秒）；无战斗经过时长时回退本地进战采样差。</summary>
    public long TimelineNowMs(ICombatFrame frame)
    {
        if (frame.Encounter.InCombat != true)
            return 0;
        if (frame.Encounter.CombatElapsedMs is > 0 and { } elapsed)
            return elapsed;
        return CombatStartSampledAtMs != long.MinValue
            ? Math.Max(0, frame.Header.SampledAtMs - CombatStartSampledAtMs)
            : 0;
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
/// 忍者跨帧运行态追踪器：维护倒计时水遁预备、倒计时取消清理、结印意图与相对爆发锚点，
/// 向纯求值阶段提供只读快照 <see cref="NinjaTrackerSnapshot"/>。
/// </summary>
internal sealed class NinjaTracker
{
    internal const long CountdownCancelThresholdMs = 1_000;

    private bool _hasObservedSession;
    private uint _territoryId;
    private ulong _runtimeSessionId;
    private long _lastSampledAtMs = long.MinValue;
    private bool _inCombat;
    private long _combatStartSampledAtMs = long.MinValue;
    private BurstAnchorTracker _burstAnchor;
    private MudraGoal _mudraGoal;
    private long? _lastPrePullCountdownMs;

    /// <summary>重置所有跨帧追踪状态。</summary>
    public void Reset()
    {
        _hasObservedSession = false;
        _territoryId = 0;
        _runtimeSessionId = 0;
        _lastSampledAtMs = long.MinValue;
        _inCombat = false;
        _combatStartSampledAtMs = long.MinValue;
        _burstAnchor.Reset();
        _mudraGoal = MudraGoal.None;
        _lastPrePullCountdownMs = null;
    }

    /// <summary>按帧观测战斗状态、相对爆发锚点、倒计时进度与倒计时取消事件，并清理过期结印意图。</summary>
    public void Observe(ICombatFrame frame, AcrTimelineView? timeline = null, EntitySnapshot? target = null)
    {
        if (_hasObservedSession
            && (frame.Header.TerritoryId != _territoryId
                || frame.Header.RuntimeSessionId != _runtimeSessionId
                || frame.Header.SampledAtMs < _lastSampledAtMs))
        {
            Reset();
        }

        _hasObservedSession = true;
        _territoryId = frame.Header.TerritoryId;
        _runtimeSessionId = frame.Header.RuntimeSessionId;
        _lastSampledAtMs = frame.Header.SampledAtMs;

        var inCombat = frame.Encounter.InCombat == true;
        if (inCombat && !_inCombat)
            _combatStartSampledAtMs = frame.Header.SampledAtMs;
        else if (!inCombat)
            _combatStartSampledAtMs = long.MinValue;
        _inCombat = inCombat;

        if (inCombat)
        {
            _lastPrePullCountdownMs = null;
            var timelineNowMs = CaptureSnapshot().TimelineNowMs(frame);
            var targetId = target?.ObjectId ?? frame.CurrentTarget.ObjectId;
            var hasPartyBuffer = RaidBuffQuery.HasPartyBuffer(frame);
            var raidOrDokumoriActive = RaidBuffQuery.ActiveRemainingMs(frame, targetId, excludePlayerSource: hasPartyBuffer) > 0;
            var timelineInAllowedBurst = timeline?.CurrentAllowedBurstEndMs(timelineNowMs) is not null;
            _burstAnchor.Observe(frame, raidOrDokumoriActive || timelineInAllowedBurst);
            return;
        }

        _burstAnchor.Observe(frame, false);

        if (frame.Encounter.CountdownRemainingMs is > 0 and var activeCountdown)
        {
            _lastPrePullCountdownMs = activeCountdown;
            return;
        }

        if (frame.Encounter.CountdownRemainingMs is 0)
        {
            _lastPrePullCountdownMs = 0;
            return;
        }

        if (_lastPrePullCountdownMs is > CountdownCancelThresholdMs)
        {
            _mudraGoal = MudraGoal.None;
            _lastPrePullCountdownMs = null;
            return;
        }

        // 取消倒计时后双方仍脱战且无激活结印时宿主不再调度 GCD，不能等到下次结印才清理旧意图。
        if (_mudraGoal != MudraGoal.None
            && frame.ExecutionWindow.PrePullOpenMs is not > 0
            && !FrameQuery.IsCurrentTargetInCombat(frame)
            && !NinjaPolicy.IsMudraActiveOrPending(frame))
        {
            _mudraGoal = MudraGoal.None;
            _lastPrePullCountdownMs = null;
        }
    }

    /// <summary>采集当前帧只读追踪器快照（纯函数，不修改内部状态）。</summary>
    public NinjaTrackerSnapshot CaptureSnapshot() =>
        new(_mudraGoal, _lastPrePullCountdownMs, _combatStartSampledAtMs, _burstAnchor);

    /// <summary>在 GCD 规则求值外部根据最终决策提交或清理结印意图。</summary>
    public void CommitGcdDecision(ICombatFrame frame, in ResolverResult result, MudraGoal startedGoal)
    {
        if (startedGoal != MudraGoal.None && result.Outcome == ResolverOutcome.Execute)
        {
            _mudraGoal = startedGoal;
            return;
        }

        if (!NinjaPolicy.IsMudraActiveOrPending(frame) && !NinjaPolicy.IsTenChiJinActiveOrPending(frame))
            _mudraGoal = MudraGoal.None;
    }
}
