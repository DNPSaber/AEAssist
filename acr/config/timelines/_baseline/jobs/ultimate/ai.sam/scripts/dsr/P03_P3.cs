using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Samurai;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 49_682, 57_682);
        plan.HoldBurstWindow("p3", 64_618, 84_311);

        plan.OnMechanic("p3_26810_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P3 苦闷怒嚎（开场高伤全团AOE交天眼通）", "P3 Resentment (Magical Raidwide / High) - Tengentsu (personal mitigation) [opener]")
            .UseCommand("mit.self.tengentsu")
            .RetryUntilWindowEnd()
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_26817_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P3 核爆灾祸（双龙眼高伤多段AOE交天眼通）", "P3 Flare Nova (Magical Multi-Hit / High) - Tengentsu (personal mitigation) [3 hits]")
            .UseCommand("mit.self.tengentsu")
            .RetryUntilWindowEnd()
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_26820_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P3 幻象冲1（高伤物理死刑交天眼通）", "P3 Mirage Dive (Physical Tankbuster / High) - Tengentsu (personal mitigation) [3 hits]")
            .UseCommand("mit.self.tengentsu")
            .RetryUntilWindowEnd()
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_26820_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 幻象冲2（高伤物理死刑交牵制）", "P3 Mirage Dive (Physical Tankbuster / High) - Feint (party physical mitigation) [2 hits]")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
    }
}
