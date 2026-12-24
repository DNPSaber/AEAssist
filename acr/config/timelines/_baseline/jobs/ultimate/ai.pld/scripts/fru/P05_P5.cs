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
            .UseCommand("mit.party.divine_veil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5_40311_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 死亡轮回（第一轮致命AOE开武装戍卫）", "P5 Akh Morn (Magical Raidwide / Lethal) - Passage of Arms (party mitigation)")
            .UseCommand("mit.party.passage_of_arms")
            .RetryUntilWindowEnd()
            .Confirm("passage-of-arms", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_40315_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 光与暗的孤翼（第一轮死刑开警戒）", "P5 Wings Dark and Light (Physical Tankbuster / Lethal) - Guardian (major personal mitigation) [tank swap]")
            .UseCommand("mit.self.sentinel")
            .RetryUntilWindowEnd()
            .Confirm("sentinel", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_40315_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 光与暗的孤翼（第一轮死刑叠圣盾阵）", "P5 Wings Dark and Light (Physical Tankbuster / Lethal) - Holy Sheltron (personal mitigation) [tank swap]")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5_39880_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 光与暗的孤翼（第一轮第二击魔法死刑开铁壁）", "P5 Wings Dark and Light (Magical Tankbuster / Lethal) - Rampart (20% personal mitigation) [tank swap]")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_40314_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 光与暗的孤翼（第一轮物理死刑开壁垒）", "P5 Wings Dark and Light (Physical Tankbuster / Lethal) - Bulwark (guaranteed block) [tank swap]")
            .UseCommand("mit.self.bulwark")
            .RetryUntilWindowEnd()
            .Confirm("bulwark", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_40314_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 光与暗的孤翼（第一轮死刑支援搭档交干预）", "P5 Wings Dark and Light (Physical Tankbuster / Lethal) - Intervention (co-tank mitigation) [tank swap]")
            .UseCommand("mit.ally.intervention")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5_40326_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 潘多拉魔盒（LB硬吃全屏致命AOE开神圣幕帘）", "P5 Pandora's Box (Magical Raidwide / Lethal) - Divine Veil (party shield)")
            .UseCommand("mit.party.divine_veil")
            .RetryUntilWindowEnd()
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_40306_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 光尘之剑（第二轮致命物理AOE交雪仇）", "P5 Fulgent Blade (Physical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_40315_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 光与暗的孤翼（第二轮死刑开铁壁）", "P5 Wings Dark and Light (Physical Tankbuster / Lethal) - Rampart (20% personal mitigation) [tank swap]")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_40315_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 光与暗的孤翼（第二轮死刑叠圣盾阵）", "P5 Wings Dark and Light (Physical Tankbuster / Lethal) - Holy Sheltron (personal mitigation) [tank swap]")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5_40314_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 光与暗的孤翼（第二轮支援搭档交干预）", "P5 Wings Dark and Light (Physical Tankbuster / Lethal) - Intervention (co-tank mitigation)")
            .UseCommand("mit.ally.intervention")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5_40306_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 光尘之剑（第三轮致命物理AOE开神圣幕帘）", "P5 Fulgent Blade (Physical Raidwide / Lethal) - Divine Veil (party shield)")
            .UseCommand("mit.party.divine_veil")
            .RetryUntilWindowEnd()
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_40311_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 死亡轮回（狂暴前致命AOE开武装戍卫）", "P5 Akh Morn (Magical Raidwide / Lethal) - Passage of Arms (party mitigation)")
            .UseCommand("mit.party.passage_of_arms")
            .RetryUntilWindowEnd()
            .Confirm("passage-of-arms", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_40312_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 死亡轮回（狂暴前致命AOE交雪仇）", "P5 Akh Morn (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
    }
}
