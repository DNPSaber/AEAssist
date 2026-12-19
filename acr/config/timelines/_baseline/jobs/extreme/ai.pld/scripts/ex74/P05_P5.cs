using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex74.Paladin;

public sealed class P05_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 16718, 31718);
        plan.AllowBurstWindow("p5", 74333, 82333);
        plan.AllowBurstWindow("p5", 136718, 151718);

        plan.OnMechanic("p5_45706_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("脱轨捶打 (TankBuster/Physical/Lethal) · 神圣领域无敌单吃", "P5 Derailment Siege (Physical Tankbuster / Lethal) - Hallowed Ground (invuln) [3 hits]")
            .UseCommand("mit.self.hallowed_ground");
        plan.OnMechanic("p5_45707_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("脱轨捶打 (TankBuster/Physical/Lethal) · 干预支援搭档", "P5 Derailment Siege (Physical Tankbuster / Lethal) - Intervention (co-tank mitigation)")
            .UseCommand("mit.ally.intervention");
        plan.OnMechanic("p5_45707_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("脱轨捶打 (TankBuster/Physical/Lethal) · 圣盾阵补强自保", "P5 Derailment Siege (Physical Tankbuster / Lethal) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p5_45716_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("高频伤害 b294 (TankBuster/Low) · 圣盾阵自保", "P5 unknown_b294 (Magical Tankbuster / Low) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p5_45716_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("高频伤害 b294 (TankBuster/Low) · 干预支援搭档", "P5 unknown_b294 (Magical Tankbuster / Low) - Intervention (co-tank mitigation) [3 hits]")
            .UseCommand("mit.ally.intervention");
        plan.OnMechanic("p5_45669_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("掉落 (Raidwide/High) · 神圣幕帘全队护盾", "P5 Plummet (Physical Raidwide / High) - Divine Veil (party shield) [2 hits]")
            .UseCommand("mit.party.divine_veil")
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_45716_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("高频伤害 b294 (TankBuster/Low) · 圣盾阵自保", "P5 unknown_b294 (Magical Tankbuster / Low) - Holy Sheltron (personal mitigation) [4 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p5_45716_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("高频伤害 b294 (TankBuster/Low) · 圣盾阵自保", "P5 unknown_b294 (Magical Tankbuster / Low) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p5_45669_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("掉落 (MultiHit/High) · 雪仇团减", "P5 Plummet (Physical Multi-Hit / High) - Reprisal (party mitigation) [3 hits]")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_45715_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("雷电爆发 (TankBuster/Lethal) · 守护者大减伤", "P5 Lightning Burst (Magical Tankbuster / Lethal) - Guardian (major personal mitigation) [2 hits]")
            .UseCommand("mit.self.sentinel")
            .Confirm("sentinel", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_45715_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("雷电爆发 (TankBuster/Lethal) · 圣盾阵叠加自保", "P5 Lightning Burst (Magical Tankbuster / Lethal) - Holy Sheltron (personal mitigation) [2 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p5_45716_5", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("高频伤害 b294 (TankBuster/Low) · 干预支援搭档", "P5 unknown_b294 (Magical Tankbuster / Low) - Intervention (co-tank mitigation)")
            .UseCommand("mit.ally.intervention");
        plan.OnMechanic("p5_45716_7", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("高频伤害 b294 (TankBuster/Low) · 圣盾阵自保", "P5 unknown_b294 (Magical Tankbuster / Low) - Holy Sheltron (personal mitigation) [3 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p5_45716_8", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("高频伤害 b294 (TankBuster/Low) · 干预支援搭档", "P5 unknown_b294 (Magical Tankbuster / Low) - Intervention (co-tank mitigation)")
            .UseCommand("mit.ally.intervention");
        plan.OnMechanic("p5_45706_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("脱轨捶打 (TankBuster/Physical/High) · 壁垒全格挡自保", "P5 Derailment Siege (Physical Tankbuster / High) - Bulwark (guaranteed block) [4 hits]")
            .UseCommand("mit.self.bulwark")
            .Confirm("bulwark", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_45707_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("脱轨捶打 (TankBuster/Physical/Lethal) · 干预支援搭档", "P5 Derailment Siege (Physical Tankbuster / Lethal) - Intervention (co-tank mitigation)")
            .UseCommand("mit.ally.intervention");
        plan.OnMechanic("p5_45707_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("脱轨捶打 (TankBuster/Physical/Lethal) · 圣盾阵叠加自保", "P5 Derailment Siege (Physical Tankbuster / Lethal) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p5_45716_9", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("高频伤害 b294 (TankBuster/Low) · 圣盾阵自保", "P5 unknown_b294 (Magical Tankbuster / Low) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p5_45716_10", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("高频伤害 b294 (TankBuster/Low) · 铁壁覆盖连续平A", "P5 unknown_b294 (Magical Tankbuster / Low) - Rampart (20% personal mitigation)")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_45716_11", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("高频伤害 b294 (TankBuster/Low) · 圣盾阵自保", "P5 unknown_b294 (Magical Tankbuster / Low) - Holy Sheltron (personal mitigation) [2 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p5_45716_13", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("高频伤害 b294 (TankBuster/Low) · 圣盾阵自保", "P5 unknown_b294 (Magical Tankbuster / Low) - Holy Sheltron (personal mitigation) [3 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p5_45716_14", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("高频伤害 b294 (TankBuster/Low) · 圣盾阵自保", "P5 unknown_b294 (Magical Tankbuster / Low) - Holy Sheltron (personal mitigation) [3 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p5_45716_15", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("高频伤害 b294 (TankBuster/Low) · 干预支援搭档", "P5 unknown_b294 (Magical Tankbuster / Low) - Intervention (co-tank mitigation) [3 hits]")
            .UseCommand("mit.ally.intervention");
        plan.OnMechanic("p5_45681_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("雷转质射线 (TankBuster/High) · 圣盾阵自保", "P5 Electray (Magical Tankbuster / High) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p5_45666_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("雷光一闪 (TankBuster/High) · 圣盾阵自保", "P5 Third Rail (Magical Tankbuster / High) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
    }
}
