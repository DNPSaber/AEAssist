using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Fru.Paladin;

public sealed class P05_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 0, 8217);
        plan.AllowBurstWindow("p5", 113217, 128217);
        plan.AllowBurstWindow("p5", 143552, 151552);
        plan.AllowBurstWindow("p5", 203552, 211552);
        plan.AllowBurstWindow("p5", 233217, 248217);
        plan.AllowBurstWindow("p5", 263552, 271552);
        plan.AllowBurstWindow("p5", 323552, 331552);
        plan.AllowBurstWindow("p5", 353217, 363552);

        plan.OnMechanic("p5_40306_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 光尘之剑（P5开场致命物理AOE开神圣幕帘）", "P5 Fulgent Blade (Physical Raidwide / Lethal) - Divine Veil (party shield) [opener]")
            .UseCommand("mit.party.divine_veil");
        plan.OnMechanic("p5_40115_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 普攻（一刀起手交圣盾阵）", "P5 unknown_9cb3 (Physical Tankbuster / Low) - Holy Sheltron (personal mitigation) [opener]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p5_40311_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 死亡轮回（第一轮致命AOE开武装戍卫）", "P5 Akh Morn (Magical Raidwide / Lethal) - Passage of Arms (party mitigation)")
            .UseCommand("mit.party.passage_of_arms")
            .Confirm("passage-of-arms", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_40315_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 光与暗的孤翼（第一轮死刑开警戒）", "P5 Wings Dark and Light (Physical Tankbuster / Lethal) - Guardian (major personal mitigation) [tank swap]")
            .UseCommand("mit.self.sentinel")
            .Confirm("sentinel", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_40315_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 光与暗的孤翼（第一轮死刑叠圣盾阵）", "P5 Wings Dark and Light (Physical Tankbuster / Lethal) - Holy Sheltron (personal mitigation) [tank swap]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p5_39880_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 光与暗的孤翼（第一轮第二击魔法死刑开铁壁）", "P5 Wings Dark and Light (Magical Tankbuster / Lethal) - Rampart (20% personal mitigation) [tank swap]")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_40314_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 光与暗的孤翼（第一轮物理死刑开壁垒）", "P5 Wings Dark and Light (Physical Tankbuster / Lethal) - Bulwark (guaranteed block) [tank swap]")
            .UseCommand("mit.self.bulwark")
            .Confirm("bulwark", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_40314_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 光与暗的孤翼（第一轮死刑支援搭档交干预）", "P5 Wings Dark and Light (Physical Tankbuster / Lethal) - Intervention (co-tank mitigation) [tank swap]")
            .UseCommand("mit.ally.intervention");
        plan.OnMechanic("p5_40115_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 普攻（死刑后高伤平A交圣盾阵）", "P5 unknown_9cb3 (Physical Tankbuster / High) - Holy Sheltron (personal mitigation) [tank swap, 2 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p5_40326_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 潘多拉魔盒（LB硬吃全屏致命AOE开神圣幕帘）", "P5 Pandora's Box (Magical Raidwide / Lethal) - Divine Veil (party shield)")
            .UseCommand("mit.party.divine_veil")
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_40306_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 光尘之剑（第二轮致命物理AOE交雪仇）", "P5 Fulgent Blade (Physical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_40115_9", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 普攻（第二轮死刑前高伤平A交圣盾阵）", "P5 unknown_9cb3 (Physical Tankbuster / High) - Holy Sheltron (personal mitigation) [tank swap, 2 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p5_40115_10", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 普攻（第二轮死刑前支援搭档交干预）", "P5 unknown_9cb3 (Physical Tankbuster / High) - Intervention (co-tank mitigation) [tank swap]")
            .UseCommand("mit.ally.intervention");
        plan.OnMechanic("p5_40315_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 光与暗的孤翼（第二轮死刑开铁壁）", "P5 Wings Dark and Light (Physical Tankbuster / Lethal) - Rampart (20% personal mitigation) [tank swap]")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_40315_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 光与暗的孤翼（第二轮死刑叠圣盾阵）", "P5 Wings Dark and Light (Physical Tankbuster / Lethal) - Holy Sheltron (personal mitigation) [tank swap]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p5_39880_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 光与暗的孤翼（第二轮开神圣领域无敌吃整段）", "P5 Wings Dark and Light (Magical Tankbuster / Lethal) - Hallowed Ground (invuln) [tank swap]")
            .UseCommand("mit.self.hallowed_ground");
        plan.OnMechanic("p5_40314_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 光与暗的孤翼（第二轮支援搭档交干预）", "P5 Wings Dark and Light (Physical Tankbuster / Lethal) - Intervention (co-tank mitigation)")
            .UseCommand("mit.ally.intervention");
        plan.OnMechanic("p5_40115_11", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 普攻（第三轮光尘前高伤物理平A开壁垒）", "P5 unknown_9cb3 (Physical Tankbuster / High) - Bulwark (guaranteed block) [tank swap, 2 hits]")
            .UseCommand("mit.self.bulwark")
            .Confirm("bulwark", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_40306_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 光尘之剑（第三轮致命物理AOE开神圣幕帘）", "P5 Fulgent Blade (Physical Raidwide / Lethal) - Divine Veil (party shield)")
            .UseCommand("mit.party.divine_veil")
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_40115_12", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 普攻（第三轮高伤平A交圣盾阵）", "P5 unknown_9cb3 (Physical Tankbuster / High) - Holy Sheltron (personal mitigation) [tank swap]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p5_40115_13", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 普攻（高伤平A开警戒）", "P5 unknown_9cb3 (Physical Tankbuster / Medium) - Guardian (major personal mitigation) [2 hits]")
            .UseCommand("mit.self.sentinel")
            .Confirm("sentinel", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_40311_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 死亡轮回（狂暴前致命AOE开武装戍卫）", "P5 Akh Morn (Magical Raidwide / Lethal) - Passage of Arms (party mitigation)")
            .UseCommand("mit.party.passage_of_arms")
            .Confirm("passage-of-arms", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_40312_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 死亡轮回（狂暴前致命AOE交雪仇）", "P5 Akh Morn (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_40115_16", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 普攻（狂暴前物理平A交圣盾阵）", "P5 unknown_9cb3 (Physical Tankbuster / Low) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
    }
}
