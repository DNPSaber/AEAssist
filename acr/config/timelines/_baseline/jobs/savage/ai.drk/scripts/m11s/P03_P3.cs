using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M11S.DarkKnight;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 19312, 34312);
        plan.AllowBurstWindow("p3", 79312, 87312);
        plan.AllowBurstWindow("p3", 139312, 154312);
        plan.AllowBurstWindow("p3", 199312, 207312);
        plan.AllowBurstWindow("p3", 259312, 274312);
        plan.AllowBurstWindow("p3", 319312, 327312);
        plan.AllowBurstWindow("p3", 379312, 394312);

        plan.OnMechanic("p3_46122_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("举世无双的霸王 (Raidwide/Physical/Lethal) - 雪仇", "P3 One and Only (Physical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46085_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("Boss 物理普攻 (TankBuster/Physical/Low) - 暗影墙覆盖至火焰流", "P3 Attack (Physical Tankbuster / Low) - Shadowed Vigil (major personal mitigation) [2 hits]")
            .UseCommand("mit.self.shadow_wall")
            .Confirm("shadow-wall", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46124_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("火焰流 (TankBuster/Magical/Lethal) - 献奉", "P3 Great Wall of Fire (Magical Tankbuster / Lethal) - Oblation (10% mitigation) [tank swap, 2 hits]")
            .UseCommand("mit.self.oblation")
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46124_1", TimelineAnchor.Impact, leadMs: 2200, windowMs: 2000)
            .Note("火焰流 (TankBuster/Magical/Lethal) - 弃明投暗", "P3 Great Wall of Fire (Magical Tankbuster / Lethal) - Dark Mind (personal magic mitigation) [tank swap, 2 hits]")
            .UseCommand("mit.self.dark_mind")
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46085_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("Boss 物理重击 (TankBuster/Physical/High) - 行尸走肉", "P3 Attack (Physical Tankbuster / High) - Living Dead (invuln) [tank swap]")
            .UseCommand("mit.self.living_dead");
        plan.OnMechanic("p3_46138_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("大火 (Raidwide/Magical/Lethal) - 暗黑布道", "P3 Fearsome Fireball (Magical Raidwide / Lethal) - Dark Missionary (party magic mitigation)")
            .UseCommand("mit.party.dark_missionary")
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46134_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("夺命链 第一段 (TankBuster/Magical/Lethal) - 献奉", "P3 Foregone Fatality (Magical Tankbuster / Lethal) - Oblation (10% mitigation) [2 hits]")
            .UseCommand("mit.self.oblation")
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46134_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("夺命链 第二段 (TankBuster/Magical/Lethal) - 铁壁", "P3 Foregone Fatality (Magical Tankbuster / Lethal) - Rampart (20% personal mitigation) [2 hits]")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46134_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("夺命链 第二段 (TankBuster/Magical/Lethal) - 弃明投暗", "P3 Foregone Fatality (Magical Tankbuster / Lethal) - Dark Mind (personal magic mitigation) [2 hits]")
            .UseCommand("mit.self.dark_mind")
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_47760_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("绝命分断击 (Raidwide/Physical/Lethal) - 雪仇", "P3 Flatliner (Physical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46085_7", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("Boss 物理普攻 (TankBuster/Physical/Low) - 暗影墙", "P3 Attack (Physical Tankbuster / Low) - Shadowed Vigil (major personal mitigation) [2 hits]")
            .UseCommand("mit.self.shadow_wall")
            .Confirm("shadow-wall", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46085_10", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("Boss 物理普攻 (TankBuster/Physical/Low) - 献奉", "P3 Attack (Physical Tankbuster / Low) - Oblation (10% mitigation) [7 hits]")
            .UseCommand("mit.self.oblation")
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46153_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("重陨石 (MultiHit/Magical/Lethal) - 暗黑布道", "P3 Massive Meteor (Magical Multi-Hit / Lethal) - Dark Missionary (party magic mitigation) [8 hits]")
            .UseCommand("mit.party.dark_missionary")
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46086_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("天顶的主宰 (Raidwide/Physical/Lethal) - 雪仇", "P3 Crown of Arcadia (Physical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46085_15", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("Boss 物理普攻 (TankBuster/Physical/Low) - 铁壁", "P3 Attack (Physical Tankbuster / Low) - Rampart (20% personal mitigation) [2 hits]")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46124_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("火焰流 (TankBuster/Magical/Lethal) - 献奉", "P3 Great Wall of Fire (Magical Tankbuster / Lethal) - Oblation (10% mitigation) [2 hits]")
            .UseCommand("mit.self.oblation")
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46085_16", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("Boss 物理普攻 (TankBuster/Physical/Low) - 暗影墙", "P3 Attack (Physical Tankbuster / Low) - Shadowed Vigil (major personal mitigation)")
            .UseCommand("mit.self.shadow_wall")
            .Confirm("shadow-wall", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46164_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("融解轰击 (TankBuster/Magical/Medium) - 弃明投暗", "P3 Atomic Impact (Magical Tankbuster / Medium) - Dark Mind (personal magic mitigation) [2 hits]")
            .UseCommand("mit.self.dark_mind")
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46166_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("轰击 (TankBuster/Magical/Lethal) - 献奉", "P3 Cosmic Kiss (Magical Tankbuster / Lethal) - Oblation (10% mitigation) [2 hits]")
            .UseCommand("mit.self.oblation")
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46169_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("王者陨石震 (MultiHit/Magical/High) - 暗黑布道", "P3 Majestic Meteowrath (Magical Multi-Hit / High) - Dark Missionary (party magic mitigation) [4 hits]")
            .UseCommand("mit.party.dark_missionary")
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46086_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("天顶的主宰 (Raidwide/Physical/Lethal) - 雪仇", "P3 Crown of Arcadia (Physical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46174_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("碎心踢 (TankBuster/Magical/High) - 弃明投暗", "P3 Heartbreak Kick (Magical Tankbuster / High) - Dark Mind (personal magic mitigation)")
            .UseCommand("mit.self.dark_mind")
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);
    }
}
