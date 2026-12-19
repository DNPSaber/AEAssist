using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M11S.Paladin;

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
            .Note("举世无双的霸王 (致命物理全屏) - 雪仇", "P3 One and Only (Physical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46085_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (物理平A) - 圣盾阵", "P3 Attack (Physical Tankbuster / Low) - Holy Sheltron (personal mitigation) [2 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p3_46124_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("火焰流 (致命魔法死刑) - 守护者", "P3 Great Wall of Fire (Magical Tankbuster / Lethal) - Guardian (major personal mitigation) [tank swap, 2 hits]")
            .UseCommand("mit.self.sentinel")
            .Confirm("sentinel", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46124_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("火焰流 (致命魔法死刑) - 圣盾阵叠减", "P3 Great Wall of Fire (Magical Tankbuster / Lethal) - Holy Sheltron (personal mitigation) [tank swap, 2 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p3_46085_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (高伤物理平A) - 壁垒", "P3 Attack (Physical Tankbuster / High) - Bulwark (guaranteed block) [tank swap]")
            .UseCommand("mit.self.bulwark")
            .Confirm("bulwark", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46085_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (高伤物理平A) - 圣盾阵", "P3 Attack (Physical Tankbuster / High) - Holy Sheltron (personal mitigation) [tank swap]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p3_46085_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (物理平A) - 圣盾阵", "P3 Attack (Physical Tankbuster / Low) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p3_46085_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (物理平A) - 圣盾阵", "P3 Attack (Physical Tankbuster / Low) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p3_46138_1", TimelineAnchor.Impact, leadMs: 1000, windowMs: 2000)
            .Note("大火 (高伤魔法全屏) - 雪仇", "P3 Fearsome Fireball (Magical Raidwide / High) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46138_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("大火 (致命魔法全屏) - 神圣幕帘", "P3 Fearsome Fireball (Magical Raidwide / Lethal) - Divine Veil (party shield)")
            .UseCommand("mit.party.divine_veil")
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46134_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("夺命链 (致命魔法死刑) - 铁壁", "P3 Foregone Fatality (Magical Tankbuster / Lethal) - Rampart (20% personal mitigation) [2 hits]")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46134_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("夺命链 (致命魔法死刑) - 圣盾阵叠减", "P3 Foregone Fatality (Magical Tankbuster / Lethal) - Holy Sheltron (personal mitigation) [2 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p3_46134_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("夺命链 (致命魔法死刑) - 圣盾阵", "P3 Foregone Fatality (Magical Tankbuster / Lethal) - Holy Sheltron (personal mitigation) [2 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p3_46085_5", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (物理平A) - 圣盾阵", "P3 Attack (Physical Tankbuster / Low) - Holy Sheltron (personal mitigation) [3 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p3_47760_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("绝命分断击 (致命物理全屏) - 武装戍卫", "P3 Flatliner (Physical Raidwide / Lethal) - Passage of Arms (party mitigation)")
            .UseCommand("mit.party.passage_of_arms")
            .Confirm("passage-of-arms", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46085_6", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (物理平A) - 圣盾阵", "P3 Attack (Physical Tankbuster / Low) - Holy Sheltron (personal mitigation) [2 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p3_46085_7", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (物理平A) - 神圣领域无敌", "P3 Attack (Physical Tankbuster / Low) - Hallowed Ground (invuln) [2 hits]")
            .UseCommand("mit.self.hallowed_ground");
        plan.OnMechanic("p3_46085_8", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (物理平A) - 圣盾阵", "P3 Attack (Physical Tankbuster / Low) - Holy Sheltron (personal mitigation) [5 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p3_46085_9", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (物理平A) - 圣盾阵", "P3 Attack (Physical Tankbuster / Low) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p3_46147_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("王者陨石震 (高伤魔法多段) - 雪仇", "P3 Majestic Meteowrath (Magical Multi-Hit / High) - Reprisal (party mitigation) [4 hits]")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46085_10", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (物理平A) - 圣盾阵", "P3 Attack (Physical Tankbuster / Low) - Holy Sheltron (personal mitigation) [7 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p3_46085_11", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (物理平A) - 圣盾阵", "P3 Attack (Physical Tankbuster / Low) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p3_46085_12", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (物理平A) - 圣盾阵", "P3 Attack (Physical Tankbuster / Low) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p3_46153_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("重陨石 (致命魔法多段) - 神圣幕帘", "P3 Massive Meteor (Magical Multi-Hit / Lethal) - Divine Veil (party shield) [8 hits]")
            .UseCommand("mit.party.divine_veil")
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46085_13", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (物理平A) - 圣盾阵", "P3 Attack (Physical Tankbuster / Low) - Holy Sheltron (personal mitigation) [2 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p3_46085_14", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (物理平A) - 圣盾阵", "P3 Attack (Physical Tankbuster / Low) - Holy Sheltron (personal mitigation) [2 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p3_46086_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("天顶的主宰 (致命物理全屏) - 雪仇", "P3 Crown of Arcadia (Physical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46085_15", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (物理平A) - 圣盾阵", "P3 Attack (Physical Tankbuster / Low) - Holy Sheltron (personal mitigation) [2 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p3_46124_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("火焰流 (致命魔法死刑) - 守护者", "P3 Great Wall of Fire (Magical Tankbuster / Lethal) - Guardian (major personal mitigation) [2 hits]")
            .UseCommand("mit.self.sentinel")
            .Confirm("sentinel", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46124_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("火焰流 (致命魔法死刑) - 圣盾阵叠减", "P3 Great Wall of Fire (Magical Tankbuster / Lethal) - Holy Sheltron (personal mitigation) [2 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p3_46085_16", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (物理平A) - 圣盾阵", "P3 Attack (Physical Tankbuster / Low) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p3_46085_17", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (物理平A) - 圣盾阵", "P3 Attack (Physical Tankbuster / Low) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p3_46085_18", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (物理平A) - 圣盾阵", "P3 Attack (Physical Tankbuster / Low) - Holy Sheltron (personal mitigation) [2 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p3_46086_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("天顶的主宰 (致命物理全屏) - 武装戍卫", "P3 Crown of Arcadia (Physical Raidwide / Lethal) - Passage of Arms (party mitigation)")
            .UseCommand("mit.party.passage_of_arms")
            .Confirm("passage-of-arms", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46085_19", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (物理平A) - 圣盾阵", "P3 Attack (Physical Tankbuster / Low) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p3_46163_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("遮天陨石 (高伤魔法全屏) - 神圣幕帘", "P3 Mammoth Meteor (Magical Raidwide / High) - Divine Veil (party shield) [2 hits]")
            .UseCommand("mit.party.divine_veil")
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46164_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("融解轰击 (魔法死刑) - 圣盾阵", "P3 Atomic Impact (Magical Tankbuster / Low) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p3_46085_20", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (物理平A) - 壁垒", "P3 Attack (Physical Tankbuster / Low) - Bulwark (guaranteed block) [4 hits]")
            .UseCommand("mit.self.bulwark")
            .Confirm("bulwark", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46085_21", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (物理平A) - 干预支援搭档", "P3 Attack (Physical Tankbuster / Low) - Intervention (co-tank mitigation) [2 hits]")
            .UseCommand("mit.ally.intervention");
        plan.OnMechanic("p3_46164_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("融解轰击 (中伤魔法死刑) - 圣盾阵", "P3 Atomic Impact (Magical Tankbuster / Medium) - Holy Sheltron (personal mitigation) [2 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p3_46164_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("融解轰击 (魔法死刑) - 干预支援搭档", "P3 Atomic Impact (Magical Tankbuster / Low) - Intervention (co-tank mitigation) [4 hits]")
            .UseCommand("mit.ally.intervention");
        plan.OnMechanic("p3_46085_22", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (物理平A) - 掩护救场", "P3 Attack (Physical Tankbuster / Low) - Cover (ally protection) [4 hits]")
            .UseCommand("mit.ally.cover");
        plan.OnMechanic("p3_46166_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("轰击 (致命魔法死刑) - 铁壁", "P3 Cosmic Kiss (Magical Tankbuster / Lethal) - Rampart (20% personal mitigation) [2 hits]")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46166_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("轰击 (致命魔法死刑) - 圣盾阵叠减", "P3 Cosmic Kiss (Magical Tankbuster / Lethal) - Holy Sheltron (personal mitigation) [2 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p3_46086_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("天顶的主宰 (致命物理全屏) - 雪仇", "P3 Crown of Arcadia (Physical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46174_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("碎心踢 (魔法死刑) - 圣盾阵", "P3 Heartbreak Kick (Magical Tankbuster / Low) - Holy Sheltron (personal mitigation) [5 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p3_46174_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("碎心踢 (高伤魔法死刑) - 圣盾阵", "P3 Heartbreak Kick (Magical Tankbuster / High) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
    }
}
