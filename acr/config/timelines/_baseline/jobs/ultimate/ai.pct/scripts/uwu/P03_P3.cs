using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Pictomancer;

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
            .Note("P3 大地之怒（泰坦落地致命AOE，交坦培拉扩散团盾）", "P3 Earthen Fury (Magical Raidwide / Lethal) - Tempera Grassa (party shield) [post-retarget]")
            .UseCommand("mit.party.tempera_grassa")
            .RetryUntilWindowEnd();
    }
}
