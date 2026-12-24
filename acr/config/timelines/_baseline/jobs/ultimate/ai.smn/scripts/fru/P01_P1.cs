using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Fru.Summoner;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 23000);
        plan.AllowBurstWindow("p1", 125000, 143000);

        plan.OnMechanic("p1_40149_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 罪雷（起手高伤连击及连锁爆印前交守护之光）", "P1 Sinsmite (Magical Multi-Hit / High) - Radiant Aegis (personal shield) [opener, 8 hits]")
            .UseCommand("mit.self.radiant_aegis")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_40170_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 光焰圆光（雾龙落地致命全屏AOE交昏乱）", "P1 Burnished Glory (Magical Raidwide / Lethal) - Addle (party magic mitigation) [post-retarget]")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_40170_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 光焰圆光（二轮致命全屏AOE及后续死刑交守护之光）", "P1 Burnished Glory (Magical Raidwide / Lethal) - Radiant Aegis (personal shield)")
            .UseCommand("mit.self.radiant_aegis")
            .RetryUntilWindowEnd();
    }
}
