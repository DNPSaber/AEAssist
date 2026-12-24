using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Tea.Scholar;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.OnPhaseEnter("p1").ApplyMutation("mut.heal.off");

        plan.AllowBurstWindow("p1", 5000, 20000);
        plan.AllowBurstWindow("p1", 125000, 140000);


        plan.OnMechanic("p1", "p1_18864_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 流体摆动 #1（高伤死刑交生命回生法）", "P1 Fluid Swing (Physical Tankbuster / High) - Protraction (max HP & healing boost)")
            .UseCommand("mit.ally.protraction")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1", "p1_18470_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 倾泻 #1（开场大AOE召唤炽天铺慰藉盾）", "P1 Cascade (Magical Raidwide / High) - Summon Seraph (party Consolation shields) [opener]")
            .UseCommand("mit.party.seraph")
            .RetryUntilWindowEnd()
            .Confirm("summon-seraph", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1", "p1_18870_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 万变水波（致命多段魔法伤害交异想的幻光）", "P1 Protean Wave (Magical Multi-Hit / Lethal) - Fey Illumination (party magic mitigation & heal boost) [3 hits]")
            .UseCommand("mit.party.fey_illumination")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1", "p1_18864_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 流体摆动 #3（高伤死刑交深谋远虑之策）", "P1 Fluid Swing (Physical Tankbuster / High) - Excogitation (single-target heal)")
            .UseCommand("mit.ally.excogitation")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1", "p1_18866_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 溅开连击（连续伤害开疾风怒涛之计）", "P1 Splash (Magical Multi-Hit / Medium) - Expedient (party mitigation & sprint) [6 hits]")
            .UseCommand("mit.party.expedient")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1", "p1_18470_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 倾泻 #2（致命全屏AOE交野战治疗阵）", "P1 Cascade (Magical Raidwide / Lethal) - Sacred Soil (party 10% mitigation & regen)")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1", "p1_18516_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1转P2 正义飞踢（落地全屏AOE交野战治疗阵）", "P1 J Kick (Magical Raidwide / High) - Sacred Soil (party 10% mitigation & regen) [post-retarget]")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();


    }
}
