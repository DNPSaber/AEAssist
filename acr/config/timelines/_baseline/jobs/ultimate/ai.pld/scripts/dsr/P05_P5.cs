using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Paladin;

public sealed class P05_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 82362, 92170);

        plan.OnMechanic("p5_25531_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 攻击（至天风枪前平A交圣盾阵）", "P5 attack (Physical Tankbuster / Medium) - Holy Sheltron (personal mitigation) [2 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p5_29346_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 穿天（至天风枪运动会支援搭档交干预）", "P5 Skyward Leap (Magical Tankbuster / Medium) - Intervention (co-tank mitigation)")
            .UseCommand("mit.ally.intervention");
        plan.OnMechanic("p5_27530_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 螺旋枪（至天风枪致命分摊死刑开警戒）", "P5 Spiral Pierce (Magical Tankbuster / Lethal) - Guardian (major personal mitigation) [2 hits]")
            .UseCommand("mit.self.sentinel");
        plan.OnMechanic("p5_27530_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 螺旋枪（至天风枪致命分摊死刑叠圣盾阵）", "P5 Spiral Pierce (Magical Tankbuster / Lethal) - Holy Sheltron (personal mitigation) [2 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p5_27537_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 苍天火液（火圈点名伤害交圣盾阵）", "P5 Liquid Heaven (Magical Tankbuster / Medium) - Holy Sheltron (personal mitigation) [6 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p5_25542_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 古代爆震（全屏致命AOE开神圣幕帘）", "P5 Ancient Quaga (Magical Raidwide / Lethal) - Divine Veil (party shield)")
            .UseCommand("mit.party.divine_veil")
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_25543_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 天踵（致命物理死刑开铁壁）", "P5 Heavenly Heel (Physical Tankbuster / Lethal) - Rampart (20% personal mitigation) [tank swap]")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_25543_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 天踵（致命物理死刑叠圣盾阵）", "P5 Heavenly Heel (Physical Tankbuster / Lethal) - Holy Sheltron (personal mitigation) [tank swap]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p5_25541_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 阿斯卡隆之威（二段致命物理死刑开壁垒）", "P5 Ascalon's Might (Physical Tankbuster / Lethal) - Bulwark (guaranteed block) [tank swap, 3 hits]")
            .UseCommand("mit.self.bulwark")
            .Confirm("bulwark", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_25541_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 阿斯卡隆之威（二段致命物理死刑开神圣领域无敌吃）", "P5 Ascalon's Might (Physical Tankbuster / Lethal) - Hallowed Ground (invuln) [tank swap, 3 hits]")
            .UseCommand("mit.self.hallowed_ground");
        plan.OnMechanic("p5_25553_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 龙眼之邪（死刻运动会点名伤害交圣盾阵）", "P5 the Dragon's Gaze (Magical Tankbuster / Low) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p5_25554_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 邪龙目光（死刻运动会支援搭档交干预）", "P5 the Dragon's Glory (Magical Tankbuster / Low) - Intervention (co-tank mitigation)")
            .UseCommand("mit.ally.intervention");
        plan.OnMechanic("p5_25542_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 古代爆震（全屏致命AOE交雪仇）", "P5 Ancient Quaga (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_25531_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 攻击（天踵前高伤平A交圣盾阵）", "P5 attack (Physical Tankbuster / High) - Holy Sheltron (personal mitigation) [tank swap]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p5_25543_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 天踵（高伤物理死刑交圣盾阵）", "P5 Heavenly Heel (Physical Tankbuster / High) - Holy Sheltron (personal mitigation) [tank swap]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p5_25541_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 阿斯卡隆之威（收尾高伤死刑支援搭档交干预）", "P5 Ascalon's Might (Physical Tankbuster / High) - Intervention (co-tank mitigation) [finale, tank swap, 3 hits]")
            .UseCommand("mit.ally.intervention");
    }
}
