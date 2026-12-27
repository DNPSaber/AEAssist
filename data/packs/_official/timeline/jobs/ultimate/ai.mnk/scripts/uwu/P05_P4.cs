using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Monk;

public sealed class P05_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.HoldBurstWindow("p4", 25384, 45521);

        plan.OnMechanic("p4_11147_1", TimelineAnchor.Impact, leadMs: 11000, windowMs: 2000)
            .Note("[D1/D2] 究极 · 金刚极意（AOE自保）", "[D1/D2] Ultima - Riddle of Earth (AoE only)")
            .UseCommand("mit.self.riddle_of_earth")
            .RetryUntilWindowEnd();
    }
}
