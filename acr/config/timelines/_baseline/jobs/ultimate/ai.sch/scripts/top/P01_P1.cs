using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Scholar;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1", "p1-end");

        plan.OnPhaseEnter("p1").ApplyMutation("mut.heal.off");

        plan.AllowBurstWindow("p1", 5000, 20000);
        plan.HoldBurstWindow("p1-end", 0, 3384);
        plan.AllowBurstWindow("p1-end", 3384, 4586);

        plan.OnMechanic("p1", "p1_31498_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 接线冲击波 #1（死刑单保交深谋远虑之策）", "P1 Blaster (Magical Tankbuster / Lethal) - Excogitation (single-target heal) [2 hits]")
            .UseCommand("mit.ally.excogitation")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1", "p1_31498_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 接线冲击波 #2（死刑交生命回生法）", "P1 Blaster (Magical Tankbuster / Lethal) - Protraction (max HP & healing boost) [2 hits]")
            .UseCommand("mit.ally.protraction")
            .RetryUntilWindowEnd()
            .Confirm("protraction", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1", "p1_31503_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 全能之主大功率波动炮 #1（跑位前召唤炽天铺慰藉盾）", "P1 Condensed Wave Cannon Kyrios (Magical Raidwide / High) - Summon Seraph (party Consolation shields) [2 hits]")
            .UseCommand("mit.party.seraph")
            .RetryUntilWindowEnd()
            .Confirm("summon-seraph", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1", "p1_31503_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P1 全能之主大功率波动炮 #1（开疾风怒涛之计减伤+加速）", "P1 Condensed Wave Cannon Kyrios (Magical Raidwide / High) - Expedient (party mitigation & sprint) [2 hits]")
            .UseCommand("mit.party.expedient")
            .RetryUntilWindowEnd()
            .Confirm("expedient", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1", "p1_31503_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 全能之主大功率波动炮 #2（落地阶段铺野战治疗阵）", "P1 Condensed Wave Cannon Kyrios (Magical Raidwide / High) - Sacred Soil (party 10% mitigation & regen) [post-retarget, 2 hits]")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1", "p1_31504_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 扩散波动炮 #2（尾段死刑交深谋远虑之策）", "P1 Diffuse Wave Cannon Kyrios (Magical Tankbuster / Lethal) - Excogitation (single-target heal) [finale, 2 hits]")
            .UseCommand("mit.ally.excogitation")
            .RetryUntilWindowEnd();
    }
}
