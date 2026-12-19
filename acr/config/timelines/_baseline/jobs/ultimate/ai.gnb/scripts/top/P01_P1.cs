using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Gunbreaker;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1", "p1-end");

        plan.AllowBurstWindow("p1", 5_000, 20_000);
        plan.AllowBurstWindow("p1", 65_000, 73_000);
        plan.HoldBurstWindow("p1-end", 0, 3_384);
        plan.AllowBurstWindow("p1-end", 3_384, 4_586);

        plan.OnMechanic("p1", "p1_31741_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P1 攻击 #1（开场物理平A死刑交石之心）", "P1 Attack (Physical Tankbuster / High) - Heart of Corundum (personal mitigation) [opener, tank swap, 3 hits]")
            .UseCommand("mit.self.heart_of_corundum")
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1", "p1_31741_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 攻击 #2（线塔前平A补极光）", "P1 Attack (Physical Tankbuster / Medium) - Aurora (regen) [2 hits]")
            .UseCommand("mit.self.aurora")
            .Confirm("aurora", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1", "p1_31498_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 冲击波 #1（连线致命魔法死刑交极光抬血）", "P1 Blaster (Magical Tankbuster / Lethal) - Aurora (regen) [2 hits]")
            .UseCommand("mit.self.aurora")
            .Confirm("aurora", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1", "p1_31498_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P1 冲击波 #1（连线致命魔法死刑叠石之心）", "P1 Blaster (Magical Tankbuster / Lethal) - Heart of Corundum (personal mitigation) [2 hits]")
            .UseCommand("mit.self.heart_of_corundum")
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1", "p1_31498_2", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .Note("P1 冲击波 #2（双连线致命死刑交星云）", "P1 Blaster (Magical Tankbuster / Lethal) - Great Nebula (major personal mitigation) [2 hits]")
            .UseCommand("mit.self.nebula")
            .Confirm("nebula", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1", "p1_31498_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 冲击波 #2（双连线致命死刑叠铁壁）", "P1 Blaster (Magical Tankbuster / Lethal) - Rampart (20% personal mitigation) [2 hits]")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1", "p1_31503_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 大功率波动炮P（全屏点名激光交雪仇）", "P1 Condensed Wave Cannon Kyrios (Magical Raidwide / High) - Reprisal (party mitigation) [2 hits]")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1", "p1_31504_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 扩散波动炮P（尾段死刑交极光抬血）", "P1 Diffuse Wave Cannon Kyrios (Magical Tankbuster / Lethal) - Aurora (regen) [finale, 2 hits]")
            .UseCommand("mit.self.aurora")
            .Confirm("aurora", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1", "p1_31504_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P1 扩散波动炮P（尾段死刑叠石之心）", "P1 Diffuse Wave Cannon Kyrios (Magical Tankbuster / Lethal) - Heart of Corundum (personal mitigation) [finale, 2 hits]")
            .UseCommand("mit.self.heart_of_corundum")
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1", "p1_31505_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 波动炮P（尾段魔法分摊交光之心）", "P1 Wave Cannon Kyrios (Magical Multi-Hit / Medium) - Heart of Light (party magic mitigation) [finale, 3 hits]")
            .UseCommand("mit.party.heart_of_light")
            .Confirm("heart-of-light", timeoutMs: 4000, phaseBound: true);
    }
}
