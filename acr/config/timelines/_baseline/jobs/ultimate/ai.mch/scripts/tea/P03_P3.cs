using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Tea.Machinist;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.OnMechanic("p3", "p3_18539_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 阿尔法之剑（时间停止后高伤多段机制交策动）", "P3 Alpha Sword (Physical Multi-Hit / High) - Tactician (party mitigation) [3 hits]")
            .UseCommand("mit.party.tactician")
            .RetryUntilWindowEnd();
    }
}
