using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex75.Gunbreaker;

public sealed class P04_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 50030, 65030);

        plan.OnMechanic("p4", "p4_49985_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 聚能波动1 (魔法死刑/中伤) · 刚玉之心", "[MT] P4 Passage of Naught 1 (Magical TB/Med) - Heart of Corundum")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4", "p4_49985_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 聚能波动1 (魔法死刑/中伤) · 刚玉之心", "[ST] P4 Passage of Naught 1 (Magical TB/Med) - Heart of Corundum")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);
    }
}
