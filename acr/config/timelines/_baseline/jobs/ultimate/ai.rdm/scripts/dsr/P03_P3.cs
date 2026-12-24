using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.RedMage;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 49682, 57682);
        plan.HoldBurstWindow("p3", 64618, 84311);

        plan.OnMechanic("p3_26810_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 苦闷怒嚎（龙眼开场高压AOE交昏乱）", "P3 Resentment (Magical Raidwide / High) - Addle (party magic mitigation) [opener]")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3_26817_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 核爆灾祸（撞球连续AOE交抗魔振奋）", "P3 Flare Nova (Magical Multi-Hit / High) - Magick Barrier (party magic mitigation & heal boost) [3 hits]")
            .UseCommand("mit.party.magick_barrier")
            .RetryUntilWindowEnd();
    }
}
