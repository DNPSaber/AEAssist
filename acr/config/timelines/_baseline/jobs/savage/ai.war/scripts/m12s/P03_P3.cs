using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M12S.Warrior;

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

        plan.OnMechanic("p3_46367_1", TimelineAnchor.Impact, leadMs: 0, windowMs: 2000)
            .Note("P3开场连击平A换坦 (高伤物理) · 铁壁覆罩并衔接后续两轮平A", "P3 Attack (Physical Tankbuster / High) - Rampart (20% personal mitigation) [opener, tank swap, 3 hits]")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46302_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("天顶猛击 (高伤魔法死刑) · 原初的血气", "P3 Top-tier Slam (Magical Tankbuster / High) - Bloodwhetting (personal mitigation & heal)")
            .UseCommand("mit.self.bloodwhetting")
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46304_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("强力魔法 (全屏魔法AOE) · 雪仇团减", "P3 Mighty Magic (Magical Raidwide / High) - Reprisal (party mitigation) [2 hits]")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46367_5", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("换坦平A (高伤物理) · 原初的血气", "P3 Attack (Physical Tankbuster / High) - Bloodwhetting (personal mitigation & heal) [tank swap, 3 hits]")
            .UseCommand("mit.self.bloodwhetting")
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46308_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("落火飞溅与平A (高伤魔法死刑) · 铁壁覆罩", "P3 Firefall Splash (Magical Tankbuster / High) - Rampart (20% personal mitigation)")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46308_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("落火飞溅 (高伤魔法死刑) · 原初的血气", "P3 Firefall Splash (Magical Tankbuster / High) - Bloodwhetting (personal mitigation & heal)")
            .UseCommand("mit.self.bloodwhetting")
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46311_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("魔力爆发与重猛击 (高伤多段魔法AOE) · 雪仇团减", "P3 Mana Burst (Magical Multi-Hit / High) - Reprisal (party mitigation) [3 hits]")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46384_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("阴怒波与重猛击连击 (高伤魔法AOE) · 摆脱团队护盾", "P3 Timeless Spite (Magical Raidwide / High) - Shake It Off (party shield) [2 hits]")
            .UseCommand("mit.party.shake_it_off")
            .Confirm("shake-it-off", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46367_12", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("换坦平A (高伤物理) · 复仇40%覆罩", "P3 Attack (Physical Tankbuster / High) - Damnation (major personal mitigation) [tank swap, 3 hits]")
            .UseCommand("mit.self.vengeance")
            .Confirm("vengeance", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46367_13", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("换坦平A (高伤物理) · 原初的血气", "P3 Attack (Physical Tankbuster / High) - Bloodwhetting (personal mitigation & heal) [tank swap, 3 hits]")
            .UseCommand("mit.self.bloodwhetting")
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46367_14", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("换坦平A (高伤物理) · 战栗抬血线", "P3 Attack (Physical Tankbuster / High) - Thrill of Battle (max HP & healing boost) [tank swap, 2 hits]")
            .UseCommand("mit.self.thrill")
            .Confirm("thrill-of-battle", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46376_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("境中奇焰 (致死魔法全屏AOE) · 雪仇团减", "P3 Arcadia Aflame (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46369_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("双重飞踢 (致死物理死刑换坦) · 铁壁", "P3 Double Sobat (Physical Tankbuster / Lethal) - Rampart (20% personal mitigation) [tank swap]")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46369_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("双重飞踢 (致死物理死刑换坦) · 原初的血气", "P3 Double Sobat (Physical Tankbuster / Lethal) - Bloodwhetting (personal mitigation & heal) [tank swap]")
            .UseCommand("mit.self.bloodwhetting")
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46374_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("魔力连击 (致死二连魔法死刑换坦) · 死斗硬吃兜底", "P3 Esoteric Finisher (Magical Tankbuster / Lethal) - Holmgang (invuln) [tank swap, 2 hits]")
            .UseCommand("mit.self.holmgang");
        plan.OnMechanic("p3_46345_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("境中奇梦一段 (致死魔法全屏AOE) · 摆脱团队护盾", "P3 Idyllic Dream (Magical Raidwide / Lethal) - Shake It Off (party shield)")
            .UseCommand("mit.party.shake_it_off")
            .Confirm("shake-it-off", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46367_23", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("陨石前五连平A · 原初的血气自持", "P3 Attack (Physical Tankbuster / Medium) - Bloodwhetting (personal mitigation & heal) [5 hits]")
            .UseCommand("mit.self.bloodwhetting")
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46367_24", TimelineAnchor.Impact, leadMs: 1000, windowMs: 2000)
            .Note("陨石前平A · 铁壁覆罩", "P3 Attack (Physical Tankbuster / Medium) - Rampart (20% personal mitigation)")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46322_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("林德布鲁姆陨石 (致死魔法全屏AOE) · 雪仇团减", "P3 Lindwurm's Meteor (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46367_25", TimelineAnchor.Impact, leadMs: 1000, windowMs: 2000)
            .Note("陨石后平A · 原初的血气自持", "P3 Attack (Physical Tankbuster / Low) - Bloodwhetting (personal mitigation & heal)")
            .UseCommand("mit.self.bloodwhetting")
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46367_27", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("境中奇奥前平A · 战栗抬血线", "P3 Attack (Physical Tankbuster / Medium) - Thrill of Battle (max HP & healing boost)")
            .UseCommand("mit.self.thrill")
            .Confirm("thrill-of-battle", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46360_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("魔力爆发 (高伤魔法死刑) · 原初的血气", "P3 Mana Burst (Magical Tankbuster / High) - Bloodwhetting (personal mitigation & heal) [2 hits]")
            .UseCommand("mit.self.bloodwhetting")
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46328_1", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .Note("林德布鲁姆闪耀与震雷 (高伤多段AOE) · 雪仇团减", "P3 Lindwurm's Glare (Magical Multi-Hit / High) - Reprisal (party mitigation) [4 hits]")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46367_31", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("闪耀后平A · 原初的血气自持", "P3 Attack (Physical Tankbuster / Medium) - Bloodwhetting (personal mitigation & heal) [2 hits]")
            .UseCommand("mit.self.bloodwhetting")
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46367_36", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("换坦平A (高伤物理) · 原初的血气", "P3 Attack (Physical Tankbuster / High) - Bloodwhetting (personal mitigation & heal) [tank swap, 4 hits]")
            .UseCommand("mit.self.bloodwhetting")
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46345_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("境中奇梦二段 (致死魔法全屏AOE) · 雪仇团减", "P3 Idyllic Dream (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46367_37", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("终盘连续高伤换坦平A · 复仇40%覆罩全段", "P3 Attack (Physical Tankbuster / High) - Damnation (major personal mitigation) [finale, tank swap]")
            .UseCommand("mit.self.vengeance")
            .Confirm("vengeance", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46374_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("魔力连击二轮 (致死魔法死刑换坦) · 铁壁", "P3 Esoteric Finisher (Magical Tankbuster / Lethal) - Rampart (20% personal mitigation) [tank swap, 2 hits]")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46374_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("魔力连击二轮 (致死魔法死刑换坦) · 原初的血气", "P3 Esoteric Finisher (Magical Tankbuster / Lethal) - Bloodwhetting (personal mitigation & heal) [tank swap, 2 hits]")
            .UseCommand("mit.self.bloodwhetting")
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46367_40", TimelineAnchor.Impact, leadMs: 1000, windowMs: 2000)
            .Note("终盘致死连击平A · 死斗硬吃兜底", "P3 Attack (Physical Tankbuster / Lethal) - Holmgang (invuln) [finale, 4 hits]")
            .UseCommand("mit.self.holmgang");
        plan.OnMechanic("p3_46367_41", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("狂暴前高伤换坦平A · 战栗抬一击线", "P3 Attack (Physical Tankbuster / High) - Thrill of Battle (max HP & healing boost) [tank swap]")
            .UseCommand("mit.self.thrill")
            .Confirm("thrill-of-battle", timeoutMs: 4000, phaseBound: true);
    }
}
