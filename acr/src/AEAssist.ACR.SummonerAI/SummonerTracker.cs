using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Summoner.SummonerActions;
using static AEAssist4.Jobs.Summoner.SummonerJobFacts;

namespace AEAssist.ACR.SummonerAI;

/// <summary>召唤师跨帧战斗计时追踪器：维护进战状态、回退战斗起算时刻与以太超流消耗防抖序列。</summary>
internal sealed class SummonerTracker
{
    private const long AetherflowPendingGraceMs = 1_500;
    private static readonly ActionCatalogKey[] AetherflowKeys = [Painflare.Key, Fester.Key];

    private bool _inCombat;
    private long _combatStartSampledAtMs = long.MinValue;
    private int _lastAetherflowStacks;
    private long _confirmedAetherflowSequence;

    /// <summary>重置跨帧战斗计时状态。</summary>
    public void Reset()
    {
        _inCombat = false;
        _combatStartSampledAtMs = long.MinValue;
        _lastAetherflowStacks = 0;
        _confirmedAetherflowSequence = 0;
    }

    /// <summary>观测当前帧的进战状态、以太超流层数变化并更新本地战斗起算时刻。</summary>
    public void Observe(ICombatFrame frame)
    {
        var inCombat = frame.Encounter.InCombat == true;
        if (inCombat && !_inCombat)
            _combatStartSampledAtMs = frame.Header.SampledAtMs;
        else if (!inCombat)
            _combatStartSampledAtMs = long.MinValue;
        _inCombat = inCombat;

        var stacks = frame.JobGauge?.Summoner?.AetherflowStacks ?? 0;
        if (stacks < _lastAetherflowStacks || (stacks >= AetherflowCap && _lastAetherflowStacks == 0))
        {
            if (FrameQuery.TryFindLatestActiveAction(in frame, AetherflowKeys, AetherflowPendingGraceMs, out var latest))
                _confirmedAetherflowSequence = Math.Max(_confirmedAetherflowSequence, latest.Sequence);
        }
        _lastAetherflowStacks = stacks;
    }

    /// <summary>判断仅剩 1 层以太超流时是否仍有近期提交的痛苦核爆/溃烂爆发/坏死爆发尚未扣层。</summary>
    public bool IsAetherflowSpendPending(ICombatFrame frame, int currentStacks) =>
        currentStacks == 1
        && FrameQuery.TryFindLatestActiveAction(in frame, AetherflowKeys, AetherflowPendingGraceMs, out var latest)
        && latest.Sequence > _confirmedAetherflowSequence;

    /// <summary>计算用于时间轴查询的当前战斗经过毫秒数。</summary>
    public long TimelineNowMs(ICombatFrame frame)
    {
        if (frame.Encounter.InCombat != true)
            return 0;
        if (frame.Encounter.CombatElapsedMs is { } elapsed)
            return Math.Max(0, elapsed);
        return _combatStartSampledAtMs != long.MinValue
            ? Math.Max(0, frame.Header.SampledAtMs - _combatStartSampledAtMs)
            : 0;
    }
}
