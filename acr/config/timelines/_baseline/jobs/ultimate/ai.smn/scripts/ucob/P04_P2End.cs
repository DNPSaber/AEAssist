using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.Summoner;

public sealed class P04_P2EndScript : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2-end");

        plan.OnMechanic("p2-end_9939_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P2 退场灵灾之焰（转场致命AOE交守护之光）", "P2 Calamitous Blaze (Magical Raidwide / Lethal) - Radiant Aegis (personal shield) [intermission]")
            .UseCommand("mit.self.radiant_aegis")
            .RetryUntilWindowEnd();
    }
}
