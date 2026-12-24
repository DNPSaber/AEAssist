using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.WhiteMage;

public sealed class P05_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.OnMechanic("p4_31615_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P4 波动炮（分摊连击高伤AOE交全大赦）", "P4 Wave Cannon (Magical Raidwide / High) - Plenary Indulgence (party AoE heal boost) [2 hits]")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd();
    }
}
