using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M11S.Warrior;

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
            .Note("举世无双的霸王 (致死转场物理AOE) · 摆脱团队护盾", "P3 One and Only (Physical Raidwide / Lethal) - Shake It Off (party shield) [intermission]")
            .UseCommand("mit.party.shake_it_off")
            .Confirm("shake-it-off", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46124_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("火焰流 (致死魔法二连死刑换坦) · 铁壁覆罩并覆盖后续平A", "P3 Great Wall of Fire (Magical Tankbuster / Lethal) - Rampart (20% personal mitigation) [tank swap, 2 hits]")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46124_1", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .Note("火焰流 (致死魔法二连死刑换坦) · 死斗硬吃兜底", "P3 Great Wall of Fire (Magical Tankbuster / Lethal) - Holmgang (invuln) [tank swap, 2 hits]")
            .UseCommand("mit.self.holmgang");
        plan.OnMechanic("p3_46138_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("大火 (致死全屏魔法AOE) · 雪仇团减", "P3 Fearsome Fireball (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46134_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("夺命链一段 (致死魔法死刑) · 原初的血气", "P3 Foregone Fatality (Magical Tankbuster / Lethal) - Bloodwhetting (personal mitigation & heal) [2 hits]")
            .UseCommand("mit.self.bloodwhetting")
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46134_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("夺命链二段 (致死魔法死刑) · 复仇40%大减", "P3 Foregone Fatality (Magical Tankbuster / Lethal) - Damnation (major personal mitigation) [2 hits]")
            .UseCommand("mit.self.vengeance")
            .Confirm("vengeance", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_47760_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("绝命分断击 (致死物理全屏AOE) · 摆脱团队护盾", "P3 Flatliner (Physical Raidwide / Lethal) - Shake It Off (party shield)")
            .UseCommand("mit.party.shake_it_off")
            .Confirm("shake-it-off", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46085_6", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("绝命分断击后平A · 铁壁覆罩", "P3 Attack (Physical Tankbuster / Low) - Rampart (20% personal mitigation) [2 hits]")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46085_10", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("王者陨石震后七连平A · 原初的血气自持", "P3 Attack (Physical Tankbuster / Low) - Bloodwhetting (personal mitigation & heal) [7 hits]")
            .UseCommand("mit.self.bloodwhetting")
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46085_12", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("重陨石前平A · 原初的血气自持", "P3 Attack (Physical Tankbuster / Low) - Bloodwhetting (personal mitigation & heal)")
            .UseCommand("mit.self.bloodwhetting")
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46153_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("重陨石 (致死多段魔法AOE) · 雪仇团减", "P3 Massive Meteor (Magical Multi-Hit / Lethal) - Reprisal (party mitigation) [8 hits]")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46086_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("天顶的主宰 (致死物理全屏AOE) · 摆脱团队护盾", "P3 Crown of Arcadia (Physical Raidwide / Lethal) - Shake It Off (party shield)")
            .UseCommand("mit.party.shake_it_off")
            .Confirm("shake-it-off", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46124_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("火焰流二轮 (致死魔法二连死刑) · 铁壁覆罩", "P3 Great Wall of Fire (Magical Tankbuster / Lethal) - Rampart (20% personal mitigation) [2 hits]")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46124_2", TimelineAnchor.Impact, leadMs: 0, windowMs: 2000)
            .Note("火焰流二轮 (致死魔法二连死刑) · 死斗硬吃兜底", "P3 Great Wall of Fire (Magical Tankbuster / Lethal) - Holmgang (invuln) [2 hits]")
            .UseCommand("mit.self.holmgang");
        plan.OnMechanic("p3_46086_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("天顶的主宰二轮 (致死物理全屏AOE) · 雪仇团减", "P3 Crown of Arcadia (Physical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46085_19", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("天顶后平A · 原初的血气自持", "P3 Attack (Physical Tankbuster / Low) - Bloodwhetting (personal mitigation & heal)")
            .UseCommand("mit.self.bloodwhetting")
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46164_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("融解轰击 (双段魔法死刑) · 战栗抬一击线", "P3 Atomic Impact (Magical Tankbuster / Medium) - Thrill of Battle (max HP & healing boost) [2 hits]")
            .UseCommand("mit.self.thrill")
            .Confirm("thrill-of-battle", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46166_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("轰击 (致死魔法死刑) · 原初的血气", "P3 Cosmic Kiss (Magical Tankbuster / Lethal) - Bloodwhetting (personal mitigation & heal) [2 hits]")
            .UseCommand("mit.self.bloodwhetting")
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46086_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("天顶的主宰三轮 (致死物理全屏AOE) · 摆脱团队护盾", "P3 Crown of Arcadia (Physical Raidwide / Lethal) - Shake It Off (party shield)")
            .UseCommand("mit.party.shake_it_off")
            .Confirm("shake-it-off", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46174_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("碎心踢一段 (五连魔法死刑) · 铁壁覆罩", "P3 Heartbreak Kick (Magical Tankbuster / Low) - Rampart (20% personal mitigation) [5 hits]")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46174_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("碎心踢二段 (高伤魔法死刑) · 原初的血气", "P3 Heartbreak Kick (Magical Tankbuster / High) - Bloodwhetting (personal mitigation & heal)")
            .UseCommand("mit.self.bloodwhetting")
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
    }
}
