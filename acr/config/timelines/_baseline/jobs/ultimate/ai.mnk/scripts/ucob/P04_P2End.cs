using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.Monk;

public sealed class P04_P2EndScript : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2-end");

        plan.OnMechanic("p2-end_9939_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2-end 灵灾之焰（转场不可选中期间AOE交真言增疗）", "P2-end Calamitous Blaze (Magical Raidwide / Lethal) - Mantra (party healing boost) [intermission]")
            .UseCommand("mit.party.mantra")
            .RetryUntilWindowEnd();
    }
}
