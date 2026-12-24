using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.Dancer;

public sealed class P03_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 0, 9355);
        plan.AllowBurstWindow("p2", 49355, 57355);
        plan.AllowBurstWindow("p2", 109355, 129355);

        plan.OnMechanic("p2_9917_1", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .Note("P2 热离子光束 #1（全屏AOE后交治疗之华尔兹抬血）", "P2 Thermionic Beam (Magical Raidwide / High) - Curing Waltz (party heal)")
            .UseCommand("mit.party.curing_waltz")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2_9917_3", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .Note("P2 热离子光束 #3（慢杀全屏AOE交治疗之华尔兹抬血）", "P2 Thermionic Beam (Magical Raidwide / High) - Curing Waltz (party heal) [slow-kill branch]")
            .UseCommand("mit.party.curing_waltz")
            .RetryUntilWindowEnd();
    }
}
