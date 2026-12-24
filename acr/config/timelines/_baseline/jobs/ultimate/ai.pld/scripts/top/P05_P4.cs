using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Paladin;

public sealed class P05_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 22555, 30555);

        plan.OnMechanic("p4_31615_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 波动炮（一轮全团高伤AOE开武装戍卫）", "P4 Wave Cannon (Magical Raidwide / High) - Passage of Arms (party mitigation) [2 hits]")
            .UseCommand("mit.party.passage_of_arms")
            .RetryUntilWindowEnd()
            .Confirm("passage-of-arms", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_31612_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 蓝屏（转P5致命全屏AOE开神圣幕帘，避免不可选中交雪仇）", "P4 Blue Screen (Magical Raidwide / Lethal) - Divine Veil (party shield)")
            .UseCommand("mit.party.divine_veil")
            .RetryUntilWindowEnd();
    }
}
