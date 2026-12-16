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

/// <summary>忍者跨帧追踪器只读快照：携带当前结印意图与上次倒计时剩余毫秒数。</summary>
internal readonly record struct NinjaTrackerSnapshot(
    MudraGoal MudraGoal,
    long? LastPrePullCountdownMs);

/// <summary>
/// 忍者跨帧运行态追踪器：维护倒计时水遁预备、倒计时取消清理及结印意图，
/// 向纯求值阶段提供只读快照 <see cref="NinjaTrackerSnapshot"/>。
/// </summary>
internal sealed class NinjaTracker
{
    internal const long CountdownCancelThresholdMs = 1_000;

    private MudraGoal _mudraGoal;
    private long? _lastPrePullCountdownMs;

    /// <summary>重置所有跨帧追踪状态。</summary>
    public void Reset()
    {
        _mudraGoal = MudraGoal.None;
        _lastPrePullCountdownMs = null;
    }

    /// <summary>按帧观测战斗状态、倒计时进度与倒计时取消事件，并清理过期结印意图。</summary>
    public void Observe(ICombatFrame frame)
    {
        if (frame.Encounter.InCombat == true)
        {
            _lastPrePullCountdownMs = null;
            return;
        }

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
            Reset();
            return;
        }

        // 取消倒计时后双方仍脱战且无激活结印时宿主不再调度 GCD，不能等到下次结印才清理旧意图。
        if (_mudraGoal != MudraGoal.None
            && frame.ExecutionWindow.PrePullOpenMs is not > 0
            && !FrameQuery.IsCurrentTargetInCombat(frame)
            && !NinjaPolicy.IsMudraActiveOrPending(frame))
        {
            Reset();
        }
    }

    /// <summary>采集当前帧只读追踪器快照（纯函数，不修改内部状态）。</summary>
    public NinjaTrackerSnapshot CaptureSnapshot() =>
        new(_mudraGoal, _lastPrePullCountdownMs);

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
