using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.Summoner;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 23000);
        plan.AllowBurstWindow("p1", 65000, 73000);
        plan.AllowBurstWindow("p1", 125000, 135645);

        plan.OnMechanic("p1_9900_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 火球（起手致命分摊AOE交昏乱）", "P1 Fireball (Magical Raidwide / Lethal) - Addle (party magic mitigation) [opener]")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd()
            .Confirm("addle", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_9897_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 死刑（首轮高伤死刑交守护之光）", "P1 Death Sentence (Physical Tankbuster / High) - Radiant Aegis (personal shield) [tank swap]")
            .UseCommand("mit.self.radiant_aegis")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_9900_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 火球（二连致命AOE及后续死刑开守护之光）", "P1 Fireball (Magical Raidwide / Lethal) - Radiant Aegis (personal shield)")
            .UseCommand("mit.self.radiant_aegis")
            .RetryUntilWindowEnd();
    }
}
