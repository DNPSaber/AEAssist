using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.Astrologian;

public sealed class P02_P1EndScript : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1-end");

        plan.AllowBurstWindow("p1-end", 0, 8855);

        plan.OnMechanic("p1-end_9912_1", TimelineAnchor.Impact, leadMs: 5000, windowMs: 2000)
            .Note("P1 退场·天崩地裂（上天转场高伤AOE交中间学派）", "P1 Heavensfall (Magical Raidwide / High) - Neutral Sect (party shield & healing boost) [intermission]")
            .UseCommand("mit.party.neutral_sect");
    }
}
