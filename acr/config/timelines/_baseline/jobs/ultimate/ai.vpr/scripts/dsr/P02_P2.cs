using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Viper;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 46_317, 54_317);
        plan.AllowBurstWindow("p2", 73_845, 93_845);
        plan.AllowBurstWindow("p2", 106_317, 114_317);

        plan.OnMechanic("p2_26382_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 邪龙·黑暗高跳与暴君之瞳（物理跃击窗口交牵制）", "P2 Dark High Jump (Physical Tankbuster / Medium) - Feint (party physical mitigation)")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
    }
}
