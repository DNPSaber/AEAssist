using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex74.Summoner;

public sealed class P04_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 0, 8088);
        plan.AllowBurstWindow("p4", 47703, 55703);

        plan.OnMechanic("p4_45714_3", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .Note("重雷 (连续分摊魔法) - 昏乱团减", "P4 Hyperconductive Plasma (Magical Multi-Hit / Low) - Addle (party magic mitigation)")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd()
            .Confirm("addle", timeoutMs: 4000, phaseBound: true);
    }
}
