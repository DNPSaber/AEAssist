using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Tea.Bard;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.OnMechanic("p3_18539_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 阿尔法之剑（时停后连续连击高伤交行吟）", "P3 Alpha Sword (Physical Multi-Hit / High) - Troubadour (party mitigation) [3 hits]")
            .UseCommand("mit.party.troubadour")
            .RetryUntilWindowEnd();
    }
}
