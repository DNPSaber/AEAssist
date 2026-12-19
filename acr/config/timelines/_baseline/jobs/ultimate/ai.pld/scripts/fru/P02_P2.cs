using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Fru.Paladin;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 17047, 25047);
        plan.AllowBurstWindow("p2", 77047, 92047);
        plan.HoldBurstWindow("p2", 179036, 204787);
        plan.AllowBurstWindow("p2", 204787, 219787);
        plan.AllowBurstWindow("p2", 257047, 265047);

        plan.OnMechanic("p2_40191_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 四剑斩（开场致命物理死刑开警戒）", "P2 Quadruple Slap (Physical Tankbuster / Lethal) - Guardian (major personal mitigation) [opener, tank swap]")
            .UseCommand("mit.self.sentinel")
            .Confirm("sentinel", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_40191_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 四剑斩（开场致命物理死刑叠圣盾阵）", "P2 Quadruple Slap (Physical Tankbuster / Lethal) - Holy Sheltron (personal mitigation) [opener, tank swap]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p2_40192_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 四剑斩（第二刀支援搭档交干预）", "P2 Quadruple Slap (Physical Tankbuster / Lethal) - Intervention (co-tank mitigation) [tank swap]")
            .UseCommand("mit.ally.intervention");
        plan.OnMechanic("p2_40192_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 四剑斩（第二刀物理死刑开壁垒）", "P2 Quadruple Slap (Physical Tankbuster / Lethal) - Bulwark (guaranteed block) [tank swap]")
            .UseCommand("mit.self.bulwark")
            .Confirm("bulwark", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_40176_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 攻击（钻石星尘前物理平A交圣盾阵）", "P2 Attack (Physical Tankbuster / High) - Holy Sheltron (personal mitigation) [tank swap, 2 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p2_40197_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 钻石星尘（DD转场致命全屏AOE开神圣幕帘）", "P2 Diamond Dust (Magical Raidwide / Lethal) - Divine Veil (party shield) [intermission]")
            .UseCommand("mit.party.divine_veil")
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_40185_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 闪光护甲（DD冲锋伤害交圣盾阵）", "P2 Shining Armor (Magical Tankbuster / Low) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p2_40211_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 神圣射线（镜子分摊致命AOE交雪仇）", "P2 Hallowed Ray (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_40176_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 攻击（镜子期平A交圣盾阵）", "P2 Attack (Physical Tankbuster / Medium) - Holy Sheltron (personal mitigation) [2 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p2_40176_6", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 攻击（光之失控前平A交圣盾阵）", "P2 Attack (Physical Tankbuster / Medium) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p2_40212_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 光之失控（光爆全屏致命AOE开神圣幕帘）", "P2 Light Rampant (Magical Raidwide / Lethal) - Divine Veil (party shield)")
            .UseCommand("mit.party.divine_veil")
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_40218_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 光流侵蚀（光爆点名交圣盾阵）", "P2 Luminous Hammer (Magical Tankbuster / Medium) - Holy Sheltron (personal mitigation) [8 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p2_40176_9", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 攻击（绝对零度前物理平A交圣盾阵）", "P2 Attack (Physical Tankbuster / Medium) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p2_40333_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 绝对零度（转冰柱不可选中致命AOE开武装戍卫）", "P2 Absolute Zero (Magical Raidwide / Lethal) - Passage of Arms (party mitigation)")
            .UseCommand("mit.party.passage_of_arms");
        plan.OnMechanic("p2_40226_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 融合光波（冰柱收尾致命全屏AOE交雪仇）", "P2 Junction (Magical Raidwide / Lethal) - Reprisal (party mitigation) [finale]")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
    }
}
