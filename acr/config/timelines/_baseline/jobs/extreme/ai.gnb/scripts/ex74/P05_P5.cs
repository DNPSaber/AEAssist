using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex74.Gunbreaker;

/// <summary>
/// 格莱杨拉波尔歼殛战 P5（脱轨捶打与终盘）绝枪战士脚本。
/// </summary>
public sealed class P05_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 16718, 31718);
        plan.AllowBurstWindow("p5", 74333, 82333);
        plan.AllowBurstWindow("p5", 136718, 151718);

        plan.OnMechanic("p5_45706_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("脱轨捶打第一段 (TankBuster/Physical/Lethal) - 大星云", "P5 Derailment Siege (Physical Tankbuster / Lethal) - Great Nebula (major personal mitigation) [3 hits]")
            .UseCommand("mit.self.nebula")
            .Confirm("nebula", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_45706_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("脱轨捶打第一段 (TankBuster/Physical/Lethal) - 铁壁", "P5 Derailment Siege (Physical Tankbuster / Lethal) - Rampart (20% personal mitigation) [3 hits]")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_45707_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("脱轨捶打第二段 (TankBuster/Physical/Lethal) - 极光", "P5 Derailment Siege (Physical Tankbuster / Lethal) - Aurora (regen)")
            .UseCommand("mit.self.aurora")
            .Confirm("aurora", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_45707_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("脱轨捶打第二段 (TankBuster/Physical/Lethal) - 超火流星无敌", "P5 Derailment Siege (Physical Tankbuster / Lethal) - Superbolide (invuln)")
            .UseCommand("mit.self.superbolide");
        plan.OnMechanic("p5_45716_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("魔导平A死刑 (TankBuster/Magical/Low) - 刚玉之心", "P5 unknown_b294 (Magical Tankbuster / Low) - Heart of Corundum (personal mitigation) [3 hits]")
            .UseCommand("mit.self.heart_of_corundum")
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_45669_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("掉落第一次 (Raidwide/Physical/High) - 雪仇全团物理减伤", "P5 Plummet (Physical Raidwide / High) - Reprisal (party mitigation) [2 hits]")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_45715_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("雷电爆发 (TankBuster/Magical/Lethal) - 刚玉之心", "P5 Lightning Burst (Magical Tankbuster / Lethal) - Heart of Corundum (personal mitigation) [2 hits]")
            .UseCommand("mit.self.heart_of_corundum")
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_45706_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("脱轨捶打第一段 (TankBuster/Physical/High) - 伪装覆盖二连死刑", "P5 Derailment Siege (Physical Tankbuster / High) - Camouflage (personal mitigation & parry) [4 hits]")
            .UseCommand("mit.self.camouflage")
            .Confirm("camouflage", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_45707_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("脱轨捶打第二段 (TankBuster/Physical/Lethal) - 极光", "P5 Derailment Siege (Physical Tankbuster / Lethal) - Aurora (regen)")
            .UseCommand("mit.self.aurora")
            .Confirm("aurora", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_45707_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("脱轨捶打第二段 (TankBuster/Physical/Lethal) - 刚玉之心", "P5 Derailment Siege (Physical Tankbuster / Lethal) - Heart of Corundum (personal mitigation)")
            .UseCommand("mit.self.heart_of_corundum")
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_45716_9", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("魔导平A死刑 (TankBuster/Magical/Low) - 铁壁", "P5 unknown_b294 (Magical Tankbuster / Low) - Rampart (20% personal mitigation)")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_45681_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("雷转质射线 (TankBuster/Magical/High) - 刚玉之心", "P5 Electray (Magical Tankbuster / High) - Heart of Corundum (personal mitigation)")
            .UseCommand("mit.self.heart_of_corundum")
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_45666_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("雷光一闪 (TankBuster/Magical/High) - 大星云", "P5 Third Rail (Magical Tankbuster / High) - Great Nebula (major personal mitigation)")
            .UseCommand("mit.self.nebula")
            .Confirm("nebula", timeoutMs: 4000, phaseBound: true);
    }
}
