using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex74.DarkKnight;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.HoldBurstWindow("p3", 28344, 34163);
        plan.AllowBurstWindow("p3", 34163, 49163);
        plan.AllowBurstWindow("p3", 91778, 99778);
        plan.AllowBurstWindow("p3", 154163, 164075);

        plan.OnMechanic("p3_45715_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 1500)
            .Note("雷电爆发 (TankBuster/Magical/Lethal) · 覆盖奉献", "P3 Lightning Burst (Magical Tankbuster / Lethal) - Oblation (10% mitigation) [2 hits]")
            .UseCommand("mit.self.oblation")
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_45715_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("雷电爆发 (TankBuster/Magical/Lethal) · 覆盖至黑夜", "P3 Lightning Burst (Magical Tankbuster / Lethal) - The Blackest Night (personal shield) [2 hits]")
            .UseCommand("mit.self.blackest_night");
        plan.OnMechanic("p3_45716_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("重击普攻 (TankBuster/Magical/Medium) · 覆盖至黑夜", "P3 unknown_b294 (Magical Tankbuster / Medium) - The Blackest Night (personal shield)")
            .UseCommand("mit.self.blackest_night");
        plan.OnMechanic("p3_45680_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("无控急行 (Raidwide/Physical/Lethal) · 覆盖雪仇", "P3 Unlimited Express (Physical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_45716_3", TimelineAnchor.Impact, leadMs: 0, windowMs: 2000)
            .Note("连击普攻 (TankBuster/Magical/Medium) · 上天结束后覆盖铁壁", "P3 unknown_b294 (Magical Tankbuster / Medium) - Rampart (20% personal mitigation)")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_45716_4", TimelineAnchor.Impact, leadMs: 0, windowMs: 2000)
            .Note("连击普攻 (TankBuster/Magical/Medium) · 覆盖暗影墙", "P3 unknown_b294 (Magical Tankbuster / Medium) - Shadowed Vigil (major personal mitigation)")
            .UseCommand("mit.self.shadow_wall")
            .Confirm("shadow-wall", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_45715_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("雷电爆发 (TankBuster/Magical/Lethal) · 覆盖弃暗投明", "P3 Lightning Burst (Magical Tankbuster / Lethal) - Dark Mind (personal magic mitigation) [2 hits]")
            .UseCommand("mit.self.dark_mind")
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_45715_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("雷电爆发 (TankBuster/Magical/Lethal) · 覆盖至黑夜", "P3 Lightning Burst (Magical Tankbuster / Lethal) - The Blackest Night (personal shield) [2 hits]")
            .UseCommand("mit.self.blackest_night");
        plan.OnMechanic("p3_45693_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("以太射线 (TankBuster/Magical/Low) · 覆盖至黑夜", "P3 Aetherial Ray (Magical Tankbuster / Low) - The Blackest Night (personal shield)")
            .UseCommand("mit.self.blackest_night");
        plan.OnMechanic("p3_45645_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("无尽狂奔 (Raidwide/Physical/Lethal) · 覆盖雪仇", "P3 Runaway Train (Physical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_45716_7", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("重击普攻 (TankBuster/Magical/Medium) · 覆盖至黑夜", "P3 unknown_b294 (Magical Tankbuster / Medium) - The Blackest Night (personal shield)")
            .UseCommand("mit.self.blackest_night");
        plan.OnMechanic("p3_45716_8", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("魔法普攻 (TankBuster/Magical/Low) · 覆盖弃暗投明", "P3 unknown_b294 (Magical Tankbuster / Low) - Dark Mind (personal magic mitigation) [2 hits]")
            .UseCommand("mit.self.dark_mind")
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_45699_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("冲击波 (Raidwide/Magical/High) · 覆盖暗黑布道", "P3 Shockwave (Magical Raidwide / High) - Dark Missionary (party magic mitigation)")
            .UseCommand("mit.party.dark_missionary")
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_45715_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("雷电爆发 (TankBuster/Magical/Lethal) · 覆盖奉献", "P3 Lightning Burst (Magical Tankbuster / Lethal) - Oblation (10% mitigation) [2 hits]")
            .UseCommand("mit.self.oblation")
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_45715_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("雷电爆发 (TankBuster/Magical/Lethal) · 覆盖至黑夜", "P3 Lightning Burst (Magical Tankbuster / Lethal) - The Blackest Night (personal shield) [2 hits]")
            .UseCommand("mit.self.blackest_night");
    }
}
