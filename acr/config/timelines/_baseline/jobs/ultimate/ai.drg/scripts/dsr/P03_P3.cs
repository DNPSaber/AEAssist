using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Dragoon;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 49682, 57682);
        plan.HoldBurstWindow("p3", 64618, 84311);

        plan.OnMechanic("p3_26820_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 幻象冲（首轮物理冲锋死刑交牵制，覆盖三连幻象冲）", "P3 Mirage Dive (Physical Tankbuster / High) - Feint (party physical mitigation) [3 hits]")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
    }
}
