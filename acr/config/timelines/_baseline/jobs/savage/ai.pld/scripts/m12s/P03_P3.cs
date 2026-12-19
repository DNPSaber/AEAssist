using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M12S.Paladin;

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
            .Note("攻击 (高伤物理平A) - 圣盾阵", "P3 Attack (Physical Tankbuster / High) - Holy Sheltron (personal mitigation) [tank swap, 3 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p3_46376_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("境中奇焰 (致命魔法全屏) - 武装戍卫", "P3 Arcadia Aflame (Magical Raidwide / Lethal) - Passage of Arms (party mitigation)")
            .UseCommand("mit.party.passage_of_arms")
            .Confirm("passage-of-arms", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46367_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (高伤物理平A) - 守护者", "P3 Attack (Physical Tankbuster / High) - Guardian (major personal mitigation) [tank swap, 3 hits]")
            .UseCommand("mit.self.sentinel")
            .Confirm("sentinel", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46367_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (高伤物理平A) - 圣盾阵", "P3 Attack (Physical Tankbuster / High) - Holy Sheltron (personal mitigation) [tank swap, 4 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p3_46302_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("天顶猛击 (高伤魔法死刑) - 圣盾阵", "P3 Top-tier Slam (Magical Tankbuster / High) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p3_46367_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (中伤物理平A) - 圣盾阵", "P3 Attack (Physical Tankbuster / Medium) - Holy Sheltron (personal mitigation) [6 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p3_46304_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("强力魔法 (高伤魔法多段) - 雪仇", "P3 Mighty Magic (Magical Multi-Hit / High) - Reprisal (party mitigation) [4 hits]")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46367_5", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (高伤物理平A) - 圣盾阵", "P3 Attack (Physical Tankbuster / High) - Holy Sheltron (personal mitigation) [tank swap, 3 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p3_46367_6", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (物理平A) - 圣盾阵", "P3 Attack (Physical Tankbuster / Low) - Holy Sheltron (personal mitigation) [4 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p3_46367_7", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (物理平A) - 圣盾阵", "P3 Attack (Physical Tankbuster / Low) - Holy Sheltron (personal mitigation) [5 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p3_46308_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("落火飞溅 (高伤魔法死刑) - 圣盾阵", "P3 Firefall Splash (Magical Tankbuster / High) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p3_46367_8", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (中伤物理平A) - 铁壁", "P3 Attack (Physical Tankbuster / Medium) - Rampart (20% personal mitigation) [3 hits]")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46311_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("魔力爆发 (高伤魔法多段) - 雪仇", "P3 Mana Burst (Magical Multi-Hit / High) - Reprisal (party mitigation) [3 hits]")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46367_9", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (物理平A) - 圣盾阵", "P3 Attack (Physical Tankbuster / Low) - Holy Sheltron (personal mitigation) [2 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p3_46384_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("阴怒波 (高伤魔法全屏) - 神圣幕帘", "P3 Timeless Spite (Magical Raidwide / High) - Divine Veil (party shield) [2 hits]")
            .UseCommand("mit.party.divine_veil")
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46367_10", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (中伤物理平A) - 圣盾阵", "P3 Attack (Physical Tankbuster / Medium) - Holy Sheltron (personal mitigation) [4 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p3_46367_11", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (高伤物理平A) - 圣盾阵", "P3 Attack (Physical Tankbuster / High) - Holy Sheltron (personal mitigation) [tank swap, 3 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p3_46367_12", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (高伤物理平A) - 圣盾阵", "P3 Attack (Physical Tankbuster / High) - Holy Sheltron (personal mitigation) [tank swap, 3 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p3_46334_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("魔力扩散 (高伤魔法全屏) - 武装戍卫", "P3 Bloody Burst (Magical Raidwide / High) - Passage of Arms (party mitigation)")
            .UseCommand("mit.party.passage_of_arms")
            .Confirm("passage-of-arms", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46367_13", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (高伤物理平A) - 圣盾阵", "P3 Attack (Physical Tankbuster / High) - Holy Sheltron (personal mitigation) [tank swap, 3 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p3_46367_14", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (高伤物理平A) - 圣盾阵", "P3 Attack (Physical Tankbuster / High) - Holy Sheltron (personal mitigation) [tank swap, 2 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p3_46367_15", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (高伤物理平A) - 圣盾阵", "P3 Attack (Physical Tankbuster / High) - Holy Sheltron (personal mitigation) [tank swap]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p3_46376_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("境中奇焰 (致命魔法全屏) - 雪仇", "P3 Arcadia Aflame (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46367_16", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (高伤物理平A) - 圣盾阵", "P3 Attack (Physical Tankbuster / High) - Holy Sheltron (personal mitigation) [tank swap]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p3_46369_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("双重飞踢 (致命物理死刑) - 守护者", "P3 Double Sobat (Physical Tankbuster / Lethal) - Guardian (major personal mitigation) [tank swap]")
            .UseCommand("mit.self.sentinel")
            .Confirm("sentinel", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46369_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("双重飞踢 (致命物理死刑) - 圣盾阵叠减", "P3 Double Sobat (Physical Tankbuster / Lethal) - Holy Sheltron (personal mitigation) [tank swap]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p3_46374_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("魔力连击 (致命魔法死刑) - 铁壁", "P3 Esoteric Finisher (Magical Tankbuster / Lethal) - Rampart (20% personal mitigation) [tank swap, 2 hits]")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46374_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("魔力连击 (致命魔法死刑) - 圣盾阵叠减", "P3 Esoteric Finisher (Magical Tankbuster / Lethal) - Holy Sheltron (personal mitigation) [tank swap, 2 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p3_46367_17", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (高伤物理平A) - 壁垒", "P3 Attack (Physical Tankbuster / High) - Bulwark (guaranteed block) [tank swap, 3 hits]")
            .UseCommand("mit.self.bulwark")
            .Confirm("bulwark", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46345_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("境中奇梦 (致命魔法全屏) - 神圣幕帘", "P3 Idyllic Dream (Magical Raidwide / Lethal) - Divine Veil (party shield)")
            .UseCommand("mit.party.divine_veil")
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46367_18", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (物理平A) - 圣盾阵", "P3 Attack (Physical Tankbuster / Low) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p3_46367_19", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (中伤物理平A) - 圣盾阵", "P3 Attack (Physical Tankbuster / Medium) - Holy Sheltron (personal mitigation) [4 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p3_46367_20", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (物理平A) - 圣盾阵", "P3 Attack (Physical Tankbuster / Low) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p3_46367_21", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (中伤物理平A) - 圣盾阵", "P3 Attack (Physical Tankbuster / Medium) - Holy Sheltron (personal mitigation) [3 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p3_46367_22", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (物理平A) - 圣盾阵", "P3 Attack (Physical Tankbuster / Low) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p3_46367_23", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (中伤物理平A) - 圣盾阵", "P3 Attack (Physical Tankbuster / Medium) - Holy Sheltron (personal mitigation) [5 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p3_46367_24", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (中伤物理平A) - 圣盾阵", "P3 Attack (Physical Tankbuster / Medium) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p3_46322_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("林德布鲁姆陨石 (致命魔法全屏) - 雪仇", "P3 Lindwurm's Meteor (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46367_25", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (物理平A) - 圣盾阵", "P3 Attack (Physical Tankbuster / Low) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p3_46367_26", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (物理平A) - 圣盾阵", "P3 Attack (Physical Tankbuster / Low) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p3_46367_27", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (中伤物理平A) - 圣盾阵", "P3 Attack (Physical Tankbuster / Medium) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p3_46367_28", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (中伤物理平A) - 圣盾阵", "P3 Attack (Physical Tankbuster / Medium) - Holy Sheltron (personal mitigation) [6 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p3_46360_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("魔力爆发 (魔法死刑) - 圣盾阵", "P3 Mana Burst (Magical Tankbuster / Low) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p3_46360_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("魔力爆发 (高伤魔法死刑) - 圣盾阵", "P3 Mana Burst (Magical Tankbuster / High) - Holy Sheltron (personal mitigation) [2 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p3_46367_29", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (中伤物理平A) - 铁壁", "P3 Attack (Physical Tankbuster / Medium) - Rampart (20% personal mitigation) [3 hits]")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46361_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("重猛击 (高伤魔法全屏) - 神圣幕帘", "P3 Heavy Slam (Magical Raidwide / High) - Divine Veil (party shield) [2 hits]")
            .UseCommand("mit.party.divine_veil")
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46367_30", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (物理平A) - 干预支援搭档", "P3 Attack (Physical Tankbuster / Low) - Intervention (co-tank mitigation) [5 hits]")
            .UseCommand("mit.ally.intervention");
        plan.OnMechanic("p3_46326_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("林德布鲁姆昏暗 (中伤魔法死刑) - 圣盾阵", "P3 Lindwurm's Dark II (Magical Tankbuster / Medium) - Holy Sheltron (personal mitigation) [2 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p3_46328_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("林德布鲁姆闪耀 (高伤魔法多段) - 武装戍卫", "P3 Lindwurm's Glare (Magical Multi-Hit / High) - Passage of Arms (party mitigation) [4 hits]")
            .UseCommand("mit.party.passage_of_arms")
            .Confirm("passage-of-arms", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46367_31", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (中伤物理平A) - 圣盾阵", "P3 Attack (Physical Tankbuster / Medium) - Holy Sheltron (personal mitigation) [2 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p3_46367_32", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (中伤物理平A) - 圣盾阵", "P3 Attack (Physical Tankbuster / Medium) - Holy Sheltron (personal mitigation) [3 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p3_46367_33", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (中伤物理平A) - 圣盾阵", "P3 Attack (Physical Tankbuster / Medium) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p3_46367_34", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (物理平A) - 圣盾阵", "P3 Attack (Physical Tankbuster / Low) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p3_46367_35", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (中伤物理平A) - 圣盾阵", "P3 Attack (Physical Tankbuster / Medium) - Holy Sheltron (personal mitigation) [2 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p3_46367_36", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (高伤物理平A) - 圣盾阵", "P3 Attack (Physical Tankbuster / High) - Holy Sheltron (personal mitigation) [tank swap, 4 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p3_46345_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("境中奇梦 (致命魔法全屏) - 雪仇", "P3 Idyllic Dream (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46367_37", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (高伤物理平A) - 圣盾阵", "P3 Attack (Physical Tankbuster / High) - Holy Sheltron (personal mitigation) [tank swap]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p3_46367_38", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (高伤物理平A) - 圣盾阵", "P3 Attack (Physical Tankbuster / High) - Holy Sheltron (personal mitigation) [tank swap, 6 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p3_46367_39", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (高伤物理平A) - 壁垒", "P3 Attack (Physical Tankbuster / High) - Bulwark (guaranteed block) [tank swap]")
            .UseCommand("mit.self.bulwark")
            .Confirm("bulwark", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46374_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("魔力连击 (致命魔法死刑) - 守护者", "P3 Esoteric Finisher (Magical Tankbuster / Lethal) - Guardian (major personal mitigation) [tank swap, 2 hits]")
            .UseCommand("mit.self.sentinel")
            .Confirm("sentinel", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46374_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("魔力连击 (致命魔法死刑) - 圣盾阵叠减", "P3 Esoteric Finisher (Magical Tankbuster / Lethal) - Holy Sheltron (personal mitigation) [tank swap, 2 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p3_46367_40", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (致命物理平A) - 铁壁", "P3 Attack (Physical Tankbuster / Lethal) - Rampart (20% personal mitigation) [4 hits]")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46367_40", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (致命物理平A) - 圣盾阵叠减", "P3 Attack (Physical Tankbuster / Lethal) - Holy Sheltron (personal mitigation) [4 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p3_46367_41", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (高伤物理平A) - 圣盾阵", "P3 Attack (Physical Tankbuster / High) - Holy Sheltron (personal mitigation) [tank swap]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p3_46367_42", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (中伤物理平A) - 神圣领域无敌", "P3 Attack (Physical Tankbuster / Medium) - Hallowed Ground (invuln) [2 hits]")
            .UseCommand("mit.self.hallowed_ground");
    }
}
