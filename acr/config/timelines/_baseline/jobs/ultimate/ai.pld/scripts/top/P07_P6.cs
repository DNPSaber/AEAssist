using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Paladin;

public sealed class P07_P6Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p6");

        plan.AllowBurstWindow("p6", 160381, 175381);
        plan.HoldBurstWindow("p6", 241126, 245884);

        plan.OnMechanic("p6_32788_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 代码：＊能＊（西格玛）（运动会读条前交雪仇）", "P6 Run: ****mi* (Sigma Version) (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p6_31602_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 超能脉冲（西格玛塔前分摊伤害交圣盾阵）", "P6 Hyper Pulse (Magical Tankbuster / High) - Holy Sheltron (personal mitigation) [2 hits]")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p6_31493_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 清除记忆污染S（西格玛分摊AOE开神圣幕帘）", "P6 Storage Violation (Magical Raidwide / Medium) - Divine Veil (party shield) [2 hits]")
            .UseCommand("mit.party.divine_veil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p6_31625_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 你好，近处世界（西格玛末尾点名交圣盾阵）", "P6 Hello, Near World (Magical Tankbuster / High) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p6_31626_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 你好，近处世界（西格玛末尾支援搭档交干预）", "P6 Hello, Near World (Magical Tankbuster / High) - Intervention (co-tank mitigation) [2 hits]")
            .UseCommand("mit.ally.intervention")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p6_33197_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 太阳射线（西格玛后双T死刑开警戒）", "P6 Solar Ray (Magical Tankbuster / Lethal) - Guardian (major personal mitigation) [tank swap]")
            .UseCommand("mit.self.sentinel")
            .RetryUntilWindowEnd()
            .Confirm("sentinel", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p6_33197_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 太阳射线（西格玛后双T死刑叠圣盾阵）", "P6 Solar Ray (Magical Tankbuster / Lethal) - Holy Sheltron (personal mitigation) [tank swap]")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p6_31490_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 太阳射线（西格玛后第二发死刑开铁壁）", "P6 Solar Ray (Magical Tankbuster / Lethal) - Rampart (20% personal mitigation) [tank swap]")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p6_32789_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 代码：＊能＊（欧米茄）（运动会读条前交雪仇）", "P6 Run: ****mi* (Omega Version) (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p6_33040_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 你好，远处世界（欧米茄第一轮点名交圣盾阵）", "P6 Hello, Distant World (Magical Tankbuster / High) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p6_31597_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 探测式波动炮（欧米茄阶段支援搭档交干预）", "P6 Oversampled Wave Cannon (Magical Tankbuster / High) - Intervention (co-tank mitigation) [2 hits]")
            .UseCommand("mit.ally.intervention")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p6_33040_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 你好，远处世界（欧米茄第二轮点名交圣盾阵）", "P6 Hello, Distant World (Magical Tankbuster / High) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p6_31626_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 你好，近处世界（欧米茄第二轮支援搭档交干预）", "P6 Hello, Near World (Magical Tankbuster / High) - Intervention (co-tank mitigation) [tank swap, 2 hits]")
            .UseCommand("mit.ally.intervention")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p6_33197_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 太阳射线（欧米茄后双T死刑交圣盾阵）", "P6 Solar Ray (Magical Tankbuster / Lethal) - Holy Sheltron (personal mitigation) [tank swap]")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p6_31490_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 太阳射线（欧米茄后第二发死刑支援搭档交干预）", "P6 Solar Ray (Magical Tankbuster / Lethal) - Intervention (co-tank mitigation) [tank swap]")
            .UseCommand("mit.ally.intervention")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p6_32626_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 盲信（转P6不可选中全团AOE开武装戍卫）", "P6 Blind Faith (Magical Raidwide / High) - Passage of Arms (party mitigation)")
            .UseCommand("mit.party.passage_of_arms")
            .RetryUntilWindowEnd();
    }
}
