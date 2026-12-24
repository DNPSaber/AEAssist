using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Paladin;

public sealed class P04_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4", "p4-end", "p5");

        plan.HoldBurstWindow("p4", 0, 446);
        plan.AllowBurstWindow("p4", 446, 15446);
        plan.AllowBurstWindow("p4", 25371, 33371);

        plan.OnMechanic("p4_25368_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 冲击波（救奥尔什方全团连击开武装戍卫）", "P4 Shockwave (Magical Multi-Hit / High) - Passage of Arms (party mitigation) [10 hits]")
            .UseCommand("mit.party.passage_of_arms")
            .RetryUntilWindowEnd()
            .Confirm("passage-of-arms", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_25369_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 光翼闪（第一发引导死刑交圣盾阵）", "P4 Brightwing (Magical Tankbuster / High) - Holy Sheltron (personal mitigation) [2 hits]")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4_25369_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 光翼闪（第三发引导死刑交圣盾阵）", "P4 Brightwing (Magical Tankbuster / High) - Holy Sheltron (personal mitigation) [2 hits]")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5_25316_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 纯洁心灵（转P5致命全屏AOE交雪仇）", "P4 Pure of Heart (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
    }
}
