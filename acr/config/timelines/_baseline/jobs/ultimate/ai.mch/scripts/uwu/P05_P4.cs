using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Machinist;

public sealed class P05_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.HoldBurstWindow("p4", 25_384, 45_521);
        plan.AllowBurstWindow("p4", 45_521, 58_741);

        plan.OnMechanic("p4", "p4_11147_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 究极（转场致命AOE交策动）", "P4 Ultima (Magical Raidwide / Lethal) - Tactician (party mitigation) [intermission]")
            .UseCommand("mit.party.tactician");
    }
}
