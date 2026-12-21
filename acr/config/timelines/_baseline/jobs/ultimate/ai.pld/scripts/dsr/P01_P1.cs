using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Paladin;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 20000);
        plan.AllowBurstWindow("p1", 65000, 73000);
        plan.HoldBurstWindow("p1", 101891, 152528);
        plan.AllowBurstWindow("p1", 152528, 167528);
        plan.AllowBurstWindow("p1", 185000, 193000);

        plan.OnMechanic("p1_25531_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 攻击（起手死刑，忠义就绪即交圣盾阵）", "P1 attack (Physical Tankbuster / High) - Holy Sheltron (personal mitigation) [opener, tank swap, 2 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p1_25541_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 阿斯卡隆之威（高伤顺劈死刑交圣盾阵）", "P1 Ascalon's Might (Physical Tankbuster / High) - Holy Sheltron (personal mitigation) [tank swap, 3 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p1_25565_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 穿天（雷枪运动会致命连击开神圣幕帘）", "P1 Skyward Leap (Magical Multi-Hit / Lethal) - Divine Veil (party shield) [3 hits]")
            .UseCommand("mit.party.divine_veil");
        plan.OnMechanic("p1_25297_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 圣盾猛击（雷枪物理点名死刑开壁垒）", "P1 Holy Shield Bash (Physical Tankbuster / Medium) - Bulwark (guaranteed block) [2 hits]")
            .UseCommand("mit.self.bulwark");
        plan.OnMechanic("p1_25551_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 邪龙魔炎（雷枪结束致命AOE开武装戍卫）", "P1 the Dragon's Rage (Magical Raidwide / Lethal) - Passage of Arms (party mitigation)")
            .UseCommand("mit.party.passage_of_arms");
        plan.OnMechanic("p1_25299_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 圣光剑舞（骑士死刑连击交圣盾阵）", "P1 Holy Bladedance (Physical Tankbuster / High) - Holy Sheltron (personal mitigation) [tank swap, 5 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p1_25542_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 古代爆震（全屏致命AOE交雪仇）", "P1 Ancient Quaga (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_25531_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 攻击（双T死刑前平A交圣盾阵）", "P1 attack (Physical Tankbuster / High) - Holy Sheltron (personal mitigation) [tank swap]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p1_25543_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 天踵（致命物理死刑开警戒）", "P1 Heavenly Heel (Physical Tankbuster / Lethal) - Guardian (major personal mitigation) [tank swap]")
            .UseCommand("mit.self.sentinel")
            .Confirm("sentinel", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_25543_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 天踵（致命物理死刑叠圣盾阵）", "P1 Heavenly Heel (Physical Tankbuster / Lethal) - Holy Sheltron (personal mitigation) [tank swap]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p1_25541_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 阿斯卡隆之威（二段顺劈死刑开铁壁）", "P1 Ascalon's Might (Physical Tankbuster / High) - Rampart (20% personal mitigation) [tank swap, 3 hits]")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_25553_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 龙眼之邪（圣杖运动会点名伤害交圣盾阵）", "P1 the Dragon's Gaze (Magical Tankbuster / Low) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p1_25554_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 邪龙目光（圣杖运动会支援搭档交干预）", "P1 the Dragon's Glory (Magical Tankbuster / Low) - Intervention (co-tank mitigation)")
            .UseCommand("mit.ally.intervention");
        plan.OnMechanic("p1_25308_1", TimelineAnchor.Start, leadMs: 0, windowMs: 6500)
            .Note("P1 圣杖·坚定信仰（远离骑士时防击退）", "P1 Faith Unmoving (prevent knockback away from the knight)")
            .Poll(TryPreventFaithUnmovingKnockback);
        plan.OnMechanic("p1_25534_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 万物终结（落地致命全屏AOE开神圣幕帘）", "P1 Ultimate End (Magical Raidwide / Lethal) - Divine Veil (party shield) [post-retarget]")
            .UseCommand("mit.party.divine_veil")
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_26377_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 灭绝之诗（转P2全屏致命AOE交雪仇）", "P1 Final Chorus (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_26416_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 攻击（尼德霍格开场高伤平A交圣盾阵）", "P1 attack (Magical Tankbuster / High) - Holy Sheltron (personal mitigation) [opener, tank swap, 3 hits]")
            .UseCommand("mit.self.sheltron");
    }

    private static bool TryPreventFaithUnmovingKnockback(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.GetDistantCastRemainingMs(12602, 25308, 4f) is not (> 650 and <= 3000))
            return false;

        ctx.InvokeCommand("util.anti_kb");
        return true;
    }
}
