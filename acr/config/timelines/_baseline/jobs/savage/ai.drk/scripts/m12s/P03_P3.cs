using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M12S.DarkKnight;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 34849, 49849);
        plan.AllowBurstWindow("p3", 94849, 102849);
        plan.AllowBurstWindow("p3", 154849, 169849);
        plan.AllowBurstWindow("p3", 214849, 222849);
        plan.AllowBurstWindow("p3", 274849, 289849);
        plan.AllowBurstWindow("p3", 334849, 342849);
        plan.AllowBurstWindow("p3", 394849, 409849);
        plan.AllowBurstWindow("p3", 454849, 462849);
        plan.AllowBurstWindow("p3", 514849, 529849);
        plan.AllowBurstWindow("p3", 574849, 582849);
        plan.AllowBurstWindow("p3", 634849, 649849);
        plan.AllowBurstWindow("p3", 694849, 700849);

        plan.OnMechanic("p3_46302_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("天顶猛击 (TankBuster/Magical/High) - 献奉", "P3 Top-tier Slam (Magical Tankbuster / High) - Oblation (10% mitigation)")
            .UseCommand("mit.self.oblation")
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46304_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("强力魔法 (Raidwide/Magical/High) - 雪仇", "P3 Mighty Magic (Magical Raidwide / High) - Reprisal (party mitigation) [2 hits]")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46367_5", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("换T物理重击 (TankBuster/Physical/High) - 铁壁", "P3 Attack (Physical Tankbuster / High) - Rampart (20% personal mitigation) [tank swap, 3 hits]")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46367_8", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("Boss 物理普攻 (TankBuster/Physical/Medium) - 献奉", "P3 Attack (Physical Tankbuster / Medium) - Oblation (10% mitigation) [3 hits]")
            .UseCommand("mit.self.oblation")
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46308_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("落火飞溅 (TankBuster/Magical/High) - 弃明投暗", "P3 Firefall Splash (Magical Tankbuster / High) - Dark Mind (personal magic mitigation)")
            .UseCommand("mit.self.dark_mind")
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46311_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("魔力爆发 (MultiHit/Magical/High) - 雪仇", "P3 Mana Burst (Magical Multi-Hit / High) - Reprisal (party mitigation) [3 hits]")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46384_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("阴怒波 (Raidwide/Magical/High) - 暗黑布道", "P3 Timeless Spite (Magical Raidwide / High) - Dark Missionary (party magic mitigation) [2 hits]")
            .UseCommand("mit.party.dark_missionary")
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46367_11", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("换T物理重击 (TankBuster/Physical/High) - 献奉", "P3 Attack (Physical Tankbuster / High) - Oblation (10% mitigation) [tank swap, 3 hits]")
            .UseCommand("mit.self.oblation")
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46367_13", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("换T物理重击 (TankBuster/Physical/High) - 暗影墙", "P3 Attack (Physical Tankbuster / High) - Shadowed Vigil (major personal mitigation) [tank swap, 3 hits]")
            .UseCommand("mit.self.shadow_wall")
            .Confirm("shadow-wall", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46367_15", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("换T物理重击 (TankBuster/Physical/High) - 行尸走肉", "P3 Attack (Physical Tankbuster / High) - Living Dead (invuln) [tank swap]")
            .UseCommand("mit.self.living_dead");
        plan.OnMechanic("p3_46376_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("境中奇焰 (Raidwide/Magical/Lethal) - 雪仇", "P3 Arcadia Aflame (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46369_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("双重飞踢 (TankBuster/Physical/Lethal) - 献奉", "P3 Double Sobat (Physical Tankbuster / Lethal) - Oblation (10% mitigation) [tank swap]")
            .UseCommand("mit.self.oblation")
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46374_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("魔力连击 (TankBuster/Magical/Lethal) - 铁壁", "P3 Esoteric Finisher (Magical Tankbuster / Lethal) - Rampart (20% personal mitigation) [tank swap, 2 hits]")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46374_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("魔力连击 (TankBuster/Magical/Lethal) - 弃明投暗", "P3 Esoteric Finisher (Magical Tankbuster / Lethal) - Dark Mind (personal magic mitigation) [tank swap, 2 hits]")
            .UseCommand("mit.self.dark_mind")
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46345_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("境中奇梦 (Raidwide/Magical/Lethal) - 暗黑布道", "P3 Idyllic Dream (Magical Raidwide / Lethal) - Dark Missionary (party magic mitigation)")
            .UseCommand("mit.party.dark_missionary")
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46322_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("林德布鲁姆陨石 (Raidwide/Magical/Lethal) - 雪仇", "P3 Lindwurm's Meteor (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46367_25", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("Boss 物理普攻 (TankBuster/Physical/Low) - 铁壁", "P3 Attack (Physical Tankbuster / Low) - Rampart (20% personal mitigation)")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46367_26", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("Boss 物理普攻 (TankBuster/Physical/Low) - 暗影墙", "P3 Attack (Physical Tankbuster / Low) - Shadowed Vigil (major personal mitigation)")
            .UseCommand("mit.self.shadow_wall")
            .Confirm("shadow-wall", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46367_28", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("Boss 物理普攻 (TankBuster/Physical/Medium) - 献奉", "P3 Attack (Physical Tankbuster / Medium) - Oblation (10% mitigation) [6 hits]")
            .UseCommand("mit.self.oblation")
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46360_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("魔力爆发 (TankBuster/Magical/High) - 弃明投暗", "P3 Mana Burst (Magical Tankbuster / High) - Dark Mind (personal magic mitigation) [2 hits]")
            .UseCommand("mit.self.dark_mind")
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46361_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("重猛击 (Raidwide/Magical/High) - 暗黑布道", "P3 Heavy Slam (Magical Raidwide / High) - Dark Missionary (party magic mitigation) [2 hits]")
            .UseCommand("mit.party.dark_missionary")
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46328_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("林德布鲁姆闪耀 (MultiHit/Magical/High) - 雪仇", "P3 Lindwurm's Glare (Magical Multi-Hit / High) - Reprisal (party mitigation) [4 hits]")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46345_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("境中奇梦 (Raidwide/Magical/Lethal) - 雪仇", "P3 Idyllic Dream (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46367_37", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("换T物理重击 (TankBuster/Physical/High) - 暗影墙", "P3 Attack (Physical Tankbuster / High) - Shadowed Vigil (major personal mitigation) [tank swap]")
            .UseCommand("mit.self.shadow_wall")
            .Confirm("shadow-wall", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46374_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("魔力连击 (TankBuster/Magical/Lethal) - 献奉", "P3 Esoteric Finisher (Magical Tankbuster / Lethal) - Oblation (10% mitigation) [tank swap, 2 hits]")
            .UseCommand("mit.self.oblation")
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46374_2", TimelineAnchor.Impact, leadMs: 2200, windowMs: 2000)
            .Note("魔力连击 (TankBuster/Magical/Lethal) - 弃明投暗", "P3 Esoteric Finisher (Magical Tankbuster / Lethal) - Dark Mind (personal magic mitigation) [tank swap, 2 hits]")
            .UseCommand("mit.self.dark_mind")
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46367_40", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("Boss 物理死刑 (TankBuster/Physical/Lethal) - 铁壁", "P3 Attack (Physical Tankbuster / Lethal) - Rampart (20% personal mitigation) [4 hits]")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
    }
}
