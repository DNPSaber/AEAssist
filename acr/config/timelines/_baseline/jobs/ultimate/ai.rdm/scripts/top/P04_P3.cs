using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.RedMage;

public sealed class P04_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3", "p3-end");

        plan.AllowBurstWindow("p3", 0, 4071);
        plan.AllowBurstWindow("p3", 41977, 49977);
        plan.AllowBurstWindow("p3", 104071, 124071);

        plan.OnMechanic("p3_31588_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 小电视·严重错误（HW结束后大AOE交昏乱）", "P3 Critical Error (Magical Raidwide / Lethal) - Addle (party magic mitigation)")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd();
    }
}
