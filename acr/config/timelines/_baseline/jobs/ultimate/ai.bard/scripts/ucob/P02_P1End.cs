using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.Bard;

public sealed class P02_P1EndScript : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1-end");

        plan.AllowBurstWindow("p1-end", 0, 9_355);

        plan.OnMechanic("p1-end_9912_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1-end 天崩地裂（转场高伤AOE兼顾陨石流交行吟）", "P1-end Heavensfall (Magical Raidwide / High) - Troubadour (party mitigation) [intermission]")
            .UseCommand("mit.party.troubadour");
    }
}
