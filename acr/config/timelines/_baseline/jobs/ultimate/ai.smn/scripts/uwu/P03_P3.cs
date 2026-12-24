using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Summoner;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.HoldBurstWindow("p3", 31699, 44024);
        plan.AllowBurstWindow("p3", 44024, 62024);
        plan.AllowBurstWindow("p3", 70830, 78830);
        plan.AllowBurstWindow("p3", 130830, 138492);

        plan.OnMechanic("p3_11152_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P3 大地之怒（泰坦落地致命AOE交守护之光）", "P3 Earthen Fury (Magical Raidwide / Lethal) - Radiant Aegis (personal shield) [post-retarget]")
            .UseCommand("mit.self.radiant_aegis")
            .RetryUntilWindowEnd();
    }
}
