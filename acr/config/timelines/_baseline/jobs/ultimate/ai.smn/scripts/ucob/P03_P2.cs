using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.Summoner;

public sealed class P03_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 0, 7355);
        plan.AllowBurstWindow("p2", 49355, 57355);
        plan.AllowBurstWindow("p2", 109355, 127355);

        plan.OnMechanic("p2_9909_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P2 巴哈姆特之爪（高伤死刑交守护之光）", "P2 Bahamut's Claw (Physical Tankbuster / High) - Radiant Aegis (personal shield) [tank swap, 5 hits]")
            .UseCommand("mit.self.radiant_aegis")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_9917_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 热离子光束（高伤全屏分摊AOE交昏乱）", "P2 Thermionic Beam (Magical Raidwide / High) - Addle (party magic mitigation)")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd();
    }
}
