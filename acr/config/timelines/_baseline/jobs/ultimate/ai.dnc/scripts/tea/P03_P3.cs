using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Tea.Dancer;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.OnMechanic("p3_18539_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 阿尔法之剑（时停后高伤多段交防守之桑巴）", "P3 Alpha Sword (Physical Multi-Hit / High) - Shield Samba (party mitigation) [3 hits]")
            .UseCommand("mit.party.shield_samba")
            .RetryUntilWindowEnd();
    }
}
