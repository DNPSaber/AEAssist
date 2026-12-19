using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex74.DarkKnight;

public sealed class P05_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 16718, 31718);
        plan.AllowBurstWindow("p5", 74333, 82333);
        plan.AllowBurstWindow("p5", 136718, 151718);

        plan.OnMechanic("p5_45706_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("脱轨捶打 第一段 (TankBuster/Physical/Lethal) · 覆盖铁壁（持续覆盖两段）", "P5 Derailment Siege (Physical Tankbuster / Lethal) - Rampart (20% personal mitigation) [3 hits]")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_45707_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("脱轨捶打 第二段 (TankBuster/Physical/Lethal) · 覆盖暗影墙", "P5 Derailment Siege (Physical Tankbuster / Lethal) - Shadowed Vigil (major personal mitigation)")
            .UseCommand("mit.self.shadow_wall")
            .Confirm("shadow-wall", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_45707_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("脱轨捶打 第二段 (TankBuster/Physical/Lethal) · 覆盖行尸走肉", "P5 Derailment Siege (Physical Tankbuster / Lethal) - Living Dead (invuln)")
            .UseCommand("mit.self.living_dead");
        plan.OnMechanic("p5_45669_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("掉落 (Raidwide/Physical/High) · 覆盖雪仇", "P5 Plummet (Physical Raidwide / High) - Reprisal (party mitigation) [2 hits]")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_45715_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("雷电爆发 (TankBuster/Magical/Lethal) · 覆盖弃暗投明", "P5 Lightning Burst (Magical Tankbuster / Lethal) - Dark Mind (personal magic mitigation) [2 hits]")
            .UseCommand("mit.self.dark_mind")
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_45707_2", TimelineAnchor.Impact, leadMs: 6500, windowMs: 2000)
            .Note("脱轨捶打 两段连击 (TankBuster/Physical/Lethal) · 提前覆盖奉献（10s 持续覆盖两段）", "P5 Derailment Siege (Physical Tankbuster / Lethal) - Oblation (10% mitigation)")
            .UseCommand("mit.self.oblation")
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_45716_9", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("后半普攻点名 (TankBuster/Magical/Low) · 覆盖铁壁", "P5 unknown_b294 (Magical Tankbuster / Low) - Rampart (20% personal mitigation)")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_45681_1", TimelineAnchor.Impact, leadMs: 4500, windowMs: 2000)
            .Note("雷转质射线 (TankBuster/Magical/High) · 覆盖暗影墙", "P5 Electray (Magical Tankbuster / High) - Shadowed Vigil (major personal mitigation)")
            .UseCommand("mit.self.shadow_wall")
            .Confirm("shadow-wall", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_45666_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("雷光一闪 (TankBuster/Magical/High) · 覆盖弃暗投明", "P5 Third Rail (Magical Tankbuster / High) - Dark Mind (personal magic mitigation)")
            .UseCommand("mit.self.dark_mind")
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);
    }
}
