using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.RedMage;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.HoldBurstWindow("p3", 31699, 44024);
        plan.AllowBurstWindow("p3", 44024, 64024);
        plan.AllowBurstWindow("p3", 70830, 78830);
        plan.AllowBurstWindow("p3", 130830, 138492);

        plan.OnMechanic("p3_11152_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 大地之怒（落地大AOE交抗魔振奋）", "P3 Earthen Fury (Magical Raidwide / Lethal) - Magick Barrier (party magic mitigation & heal boost) [post-retarget]")
            .UseCommand("mit.party.magick_barrier")
            .RetryUntilWindowEnd();
    }
}
