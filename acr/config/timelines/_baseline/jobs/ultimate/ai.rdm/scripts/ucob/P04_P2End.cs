using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.RedMage;

public sealed class P04_P2EndScript : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2-end");

        plan.OnMechanic("p2-end_9939_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 退场灵灾之焰（转场致命AOE交抗魔振奋）", "P2 Calamitous Blaze (Magical Raidwide / Lethal) - Magick Barrier (party magic mitigation & heal boost) [intermission]")
            .UseCommand("mit.party.magick_barrier")
            .RetryUntilWindowEnd();
    }
}
