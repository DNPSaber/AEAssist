using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Ninja;

public sealed class P05_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.HoldBurstWindow("p4", 25_384, 45_521);
        plan.AllowBurstWindow("p4", 45_521, 58_741);

        plan.OnMechanic("p4_11147_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P4 究极（转场致命全屏AOE开残影自保）", "P4 Ultima (Magical Raidwide / Lethal) - Shade Shift (personal shield) [intermission]")
            .UseCommand("mit.self.shade_shift");
    }
}
