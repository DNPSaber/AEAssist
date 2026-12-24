using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Dragoon;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1", "wind-end");

        plan.AllowBurstWindow("p1", 5000, 25000);
        plan.HoldBurstWindow("p1", 125000, 132344);
        plan.HoldBurstWindow("wind-end", 0, 6331);

        plan.OnMechanic("p1_11088_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 风神下行突风（首轮物理顺劈死刑交牵制）", "P1 Downburst (Physical Tankbuster / Medium) - Feint (party physical mitigation)")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_11088_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 末段下行突风（低血量物理顺劈死刑交牵制）", "P1 Downburst (Physical Tankbuster / High) - Feint (party physical mitigation)")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
    }
}
