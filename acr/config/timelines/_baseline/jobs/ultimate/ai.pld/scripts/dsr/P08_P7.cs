using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Paladin;

public sealed class P08_P7Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p7");

        plan.HoldBurstWindow("p7", 29754, 84086);
        plan.AllowBurstWindow("p7", 84086, 99086);
        plan.AllowBurstWindow("p7", 143550, 151550);
        plan.AllowBurstWindow("p7", 204086, 219086);
        plan.AllowBurstWindow("p7", 263550, 271550);

        plan.OnMechanic("p7_28063_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 三剑一体（第一轮第一刀死刑交圣盾阵）", "P7 Trinity (Magical Tankbuster / High) - Holy Sheltron (personal mitigation) [tank swap]")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7_28064_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 三剑一体（第一轮第一刀死刑开警戒）", "P7 Trinity (Magical Tankbuster / High) - Guardian (major personal mitigation) [tank swap]")
            .UseCommand("mit.self.sentinel")
            .RetryUntilWindowEnd()
            .Confirm("sentinel", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p7_28063_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 三剑一体（第一轮第二刀死刑开铁壁）", "P7 Trinity (Magical Tankbuster / High) - Rampart (20% personal mitigation) [tank swap]")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p7_28064_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 三剑一体（第一轮第二刀支援搭档交干预）", "P7 Trinity (Magical Tankbuster / High) - Intervention (co-tank mitigation) [tank swap]")
            .UseCommand("mit.ally.intervention")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7_28065_2", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .Note("P7 三剑一体（第一轮第二刀物理顺劈开壁垒）", "P7 Trinity (Physical Tankbuster / High) - Bulwark (guaranteed block)")
            .UseCommand("mit.self.bulwark")
            .RetryUntilWindowEnd()
            .Confirm("bulwark", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p7_29454_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 死亡轮回剑（第一轮分摊死刑交圣盾阵）", "P7 Akh Morn's Edge (Magical Tankbuster / High) - Holy Sheltron (personal mitigation) [tank swap]")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7_28055_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 死亡轮回剑（第一轮末尾支援搭档交干预）", "P7 Akh Morn's Edge (Magical Tankbuster / High) - Intervention (co-tank mitigation) [tank swap, 4 hits]")
            .UseCommand("mit.ally.intervention")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7_28063_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 三剑一体（第二轮第一刀死刑交圣盾阵）", "P7 Trinity (Magical Tankbuster / High) - Holy Sheltron (personal mitigation) [tank swap]")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7_28064_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 三剑一体（第二轮救场掩护队友）", "P7 Trinity (Magical Tankbuster / High) - Cover (ally protection) [tank swap]")
            .UseCommand("mit.ally.cover")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7_28065_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 三剑一体（第二轮第二刀支援搭档交干预）", "P7 Trinity (Physical Tankbuster / High) - Intervention (co-tank mitigation)")
            .UseCommand("mit.ally.intervention")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7_28058_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 十亿核爆剑（第一轮致命AOE开神圣幕帘）", "P7 Gigaflare's Edge (Magical Raidwide / Lethal) - Divine Veil (party shield)")
            .UseCommand("mit.party.divine_veil")
            .RetryUntilWindowEnd()
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p7_28114_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 十亿核爆剑（第一轮致命AOE交雪仇）", "P7 Gigaflare's Edge (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p7_28063_5", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 三剑一体（第三轮第一刀死刑交圣盾阵）", "P7 Trinity (Magical Tankbuster / High) - Holy Sheltron (personal mitigation) [tank swap]")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7_28064_5", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 三剑一体（第三轮第一刀支援搭档交干预）", "P7 Trinity (Magical Tankbuster / High) - Intervention (co-tank mitigation) [tank swap]")
            .UseCommand("mit.ally.intervention")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7_28063_7", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 三剑一体（第四轮第一刀死刑交圣盾阵）", "P7 Trinity (Magical Tankbuster / High) - Holy Sheltron (personal mitigation) [tank swap]")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7_28064_7", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 三剑一体（第四轮第一刀支援搭档交干预）", "P7 Trinity (Magical Tankbuster / High) - Intervention (co-tank mitigation) [tank swap]")
            .UseCommand("mit.ally.intervention")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7_29452_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 死亡轮回剑（第二轮分摊支援搭档交干预）", "P7 Akh Morn's Edge (Magical Tankbuster / High) - Intervention (co-tank mitigation) [tank swap]")
            .UseCommand("mit.ally.intervention")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7_29454_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 死亡轮回剑（第二轮分摊死刑交圣盾阵）", "P7 Akh Morn's Edge (Magical Tankbuster / High) - Holy Sheltron (personal mitigation) [tank swap]")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7_28054_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 死亡轮回剑（第二轮全团多段连击开武装戍卫）", "P7 Akh Morn's Edge (Magical Multi-Hit / High) - Passage of Arms (party mitigation) [6 hits]")
            .UseCommand("mit.party.passage_of_arms")
            .RetryUntilWindowEnd()
            .Confirm("passage-of-arms", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p7_28063_9", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 三剑一体（第五轮第一刀死刑交圣盾阵）", "P7 Trinity (Magical Tankbuster / High) - Holy Sheltron (personal mitigation) [tank swap]")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7_28064_9", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 三剑一体（第五轮第一刀支援搭档交干预）", "P7 Trinity (Magical Tankbuster / High) - Intervention (co-tank mitigation) [tank swap]")
            .UseCommand("mit.ally.intervention")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7_28058_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 十亿核爆剑（第二轮致命AOE交雪仇）", "P7 Gigaflare's Edge (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p7_28063_11", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 三剑一体（第六轮第一刀支援搭档交干预）", "P7 Trinity (Magical Tankbuster / High) - Intervention (co-tank mitigation) [tank swap]")
            .UseCommand("mit.ally.intervention")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7_28065_11", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 三剑一体（第六轮第一刀死刑交圣盾阵）", "P7 Trinity (Physical Tankbuster / High) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7_28115_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 十亿核爆剑（第二轮尾段高伤AOE开神圣幕帘）", "P7 Gigaflare's Edge (Magical Raidwide / High) - Divine Veil (party shield) [finale]")
            .UseCommand("mit.party.divine_veil")
            .RetryUntilWindowEnd()
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p7_28063_13", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 三剑一体（第七轮第一刀死刑交圣盾阵）", "P7 Trinity (Magical Tankbuster / High) - Holy Sheltron (personal mitigation) [tank swap]")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7_28064_13", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 三剑一体（第七轮第一刀支援搭档交干预）", "P7 Trinity (Magical Tankbuster / High) - Intervention (co-tank mitigation) [tank swap]")
            .UseCommand("mit.ally.intervention")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7_28063_14", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 三剑一体（第七轮救场掩护队友）", "P7 Trinity (Magical Tankbuster / High) - Cover (ally protection) [tank swap]")
            .UseCommand("mit.ally.cover")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7_29452_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 死亡轮回剑（第三轮分摊支援搭档交干预）", "P7 Akh Morn's Edge (Magical Tankbuster / High) - Intervention (co-tank mitigation) [tank swap]")
            .UseCommand("mit.ally.intervention")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7_28055_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 死亡轮回剑（第三轮末尾致命死刑开警戒）", "P7 Akh Morn's Edge (Magical Tankbuster / Lethal) - Guardian (major personal mitigation) [tank swap, 6 hits]")
            .UseCommand("mit.self.sentinel")
            .RetryUntilWindowEnd()
            .Confirm("sentinel", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p7_28055_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 死亡轮回剑（第三轮末尾致命死刑叠圣盾阵）", "P7 Akh Morn's Edge (Magical Tankbuster / Lethal) - Holy Sheltron (personal mitigation) [tank swap, 6 hits]")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7_28064_15", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 三剑一体（狂暴前第一刀致命死刑开铁壁）", "P7 Trinity (Magical Tankbuster / Lethal) - Rampart (20% personal mitigation)")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p7_28064_15", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 三剑一体（狂暴前第一刀致命死刑叠圣盾阵）", "P7 Trinity (Magical Tankbuster / Lethal) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7_28065_15", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 三剑一体（狂暴前第一刀支援搭档交干预）", "P7 Trinity (Physical Tankbuster / High) - Intervention (co-tank mitigation)")
            .UseCommand("mit.ally.intervention")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7_28065_16", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 三剑一体（狂暴前第二刀物理顺劈开壁垒）", "P7 Trinity (Physical Tankbuster / High) - Bulwark (guaranteed block)")
            .UseCommand("mit.self.bulwark")
            .RetryUntilWindowEnd()
            .Confirm("bulwark", timeoutMs: 4000, phaseBound: true);
    }
}
