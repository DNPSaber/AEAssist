using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.WhiteMage;

public sealed class P05_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.HoldBurstWindow("p4", 25384, 45521);
        plan.AllowBurstWindow("p4", 45521, 58741);

        plan.OnMechanic("p4_11147_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 究极转场（致命AOE交节制）", "P4 Ultima (Magical Raidwide / Lethal) - Temperance (party mitigation & healing boost) [intermission]")
            .UseCommand("mit.party.temperance");
    }
}
