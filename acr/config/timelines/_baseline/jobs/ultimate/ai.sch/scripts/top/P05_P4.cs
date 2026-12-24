using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Scholar;

public sealed class P05_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.OnMechanic("p4", "p4_31615_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 波动炮连击（高伤AOE前召唤炽天铺慰藉盾）", "P4 Wave Cannon (Magical Raidwide / High) - Summon Seraph (party Consolation shields) [2 hits]")
            .UseCommand("mit.party.seraph")
            .RetryUntilWindowEnd()
            .Confirm("summon-seraph", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4", "p4_31612_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 蓝屏（进P5转场致命AOE交野战治疗阵）", "P4 Blue Screen (Magical Raidwide / Lethal) - Sacred Soil (party 10% mitigation & regen) [intermission]")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();
    }
}
