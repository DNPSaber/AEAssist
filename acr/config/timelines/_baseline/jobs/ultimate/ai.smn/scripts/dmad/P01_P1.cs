using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dmad.Summoner;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 23000);
        plan.AllowBurstWindow("p1", 65000, 73000);
        plan.AllowBurstWindow("p1", 125000, 143000);
        plan.AllowBurstWindow("p1", 185000, 193000);

        plan.OnMechanic("p1_50179_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 恶狠狠毁荡（起手致命死刑交守护之光）", "P1 Revolting Ruin III (Magical Tankbuster / Lethal) - Radiant Aegis (personal shield) [opener, tank swap]")
            .UseCommand("mit.self.radiant_aegis")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_47786_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 爆炸（首轮致命分摊连击交昏乱）", "P1 Explosion (Magical Multi-Hit / Lethal) - Addle (party magic mitigation) [4 hits]")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_50722_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 制裁之光（二轮致命全屏AOE及后续超驱动开守护之光）", "P1 Light of Judgment (Magical Raidwide / Lethal) - Radiant Aegis (personal shield)")
            .UseCommand("mit.self.radiant_aegis")
            .RetryUntilWindowEnd();
    }
}
