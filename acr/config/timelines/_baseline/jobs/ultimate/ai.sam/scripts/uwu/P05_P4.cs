using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Samurai;

public sealed class P05_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.HoldBurstWindow("p4", 25_384, 45_521);
        plan.AllowBurstWindow("p4", 45_521, 58_741);

        plan.OnMechanic("p4_11147_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P4 究极（转场致命AOE开天眼通自保）", "P4 Ultima (Magical Raidwide / Lethal) - Tengentsu (personal mitigation) [intermission]")
            .UseCommand("mit.self.tengentsu");
    }
}
