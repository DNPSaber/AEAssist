using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Paladin;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1", "p1-end");

        plan.AllowBurstWindow("p1", 5000, 20000);
        plan.AllowBurstWindow("p1", 65000, 73000);
        plan.HoldBurstWindow("p1-end", 0, 3384);
        plan.AllowBurstWindow("p1-end", 3384, 4586);

        plan.OnMechanic("p1_31741_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 攻击（起手物理死刑开壁垒）", "P1 Attack (Physical Tankbuster / High) - Bulwark (guaranteed block) [opener, tank swap, 3 hits]")
            .UseCommand("mit.self.bulwark")
            .Confirm("bulwark", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_31492_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 清除记忆污染S（死刑点名交圣盾阵）", "P1 Storage Violation (Magical Tankbuster / Medium) - Holy Sheltron (personal mitigation) [2 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p1_31498_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 冲击波（拉线连段致命死刑开警戒）", "P1 Blaster (Magical Tankbuster / Lethal) - Guardian (major personal mitigation) [2 hits]")
            .UseCommand("mit.self.sentinel")
            .Confirm("sentinel", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_31492_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 清除记忆污染S（支援搭档交干预）", "P1 Storage Violation (Magical Tankbuster / Medium) - Intervention (co-tank mitigation) [2 hits]")
            .UseCommand("mit.ally.intervention");
        plan.OnMechanic("p1_31498_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 冲击波（拉线连段致命死刑开铁壁）", "P1 Blaster (Magical Tankbuster / Lethal) - Rampart (20% personal mitigation) [2 hits]")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_31498_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 冲击波（拉线连段致命死刑叠圣盾阵）", "P1 Blaster (Magical Tankbuster / Lethal) - Holy Sheltron (personal mitigation) [2 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p1_31503_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 大功率波动炮P（全团高伤AOE开神圣幕帘）", "P1 Condensed Wave Cannon Kyrios (Magical Raidwide / High) - Divine Veil (party shield) [2 hits]")
            .UseCommand("mit.party.divine_veil")
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_31502_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 跟踪导弹P（激光点名死刑交圣盾阵）", "P1 Guided Missile Kyrios (Magical Tankbuster / High) - Holy Sheltron (personal mitigation) [2 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p1_31503_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 大功率波动炮P（第二轮全团高伤AOE交雪仇）", "P1 Condensed Wave Cannon Kyrios (Magical Raidwide / High) - Reprisal (party mitigation) [2 hits]")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_31504_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 扩散波动炮P（收尾致命魔法死刑交圣盾阵）", "P1 Diffuse Wave Cannon Kyrios (Magical Tankbuster / Lethal) - Holy Sheltron (personal mitigation) [finale, 2 hits]")
            .UseCommand("mit.self.sheltron");
    }
}
