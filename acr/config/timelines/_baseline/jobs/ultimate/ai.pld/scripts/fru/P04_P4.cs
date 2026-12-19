using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Fru.Paladin;

public sealed class P04_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4", "p4-end");

        plan.AllowBurstWindow("p4", 11808, 26808);
        plan.AllowBurstWindow("p4", 64068, 72068);
        plan.HoldBurstWindow("p4", 104891, 153733);
        plan.AllowBurstWindow("p4", 153733, 160516);
        plan.AllowBurstWindow("p4-end", 0, 8217);

        plan.OnMechanic("p4_40177_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 攻击（双体开场高伤死刑交圣盾阵）", "P4 Attack (Magical Tankbuster / High) - Holy Sheltron (personal mitigation) [opener, tank swap, 3 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p4_40178_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 攻击（双体开场支援搭档交干预）", "P4 Attack (Magical Tankbuster / High) - Intervention (co-tank mitigation) [opener, tank swap]")
            .UseCommand("mit.ally.intervention");
        plan.OnMechanic("p4_40239_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 光与暗的龙诗（一运开场致命AOE开武装戍卫）", "P4 Darklit Dragonsong (Magical Raidwide / Lethal) - Passage of Arms (party mitigation) [opener]")
            .UseCommand("mit.party.passage_of_arms")
            .Confirm("passage-of-arms", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_40284_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 真夜舞蹈（第一段引导致命物理死刑开警戒）", "P4 Somber Dance (Physical Tankbuster / Lethal) - Guardian (major personal mitigation)")
            .UseCommand("mit.self.sentinel")
            .Confirm("sentinel", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_40284_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 真夜舞蹈（第一段引导致命物理死刑叠圣盾阵）", "P4 Somber Dance (Physical Tankbuster / Lethal) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p4_40285_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 真夜舞蹈（第二段支援搭档交干预）", "P4 Somber Dance (Physical Tankbuster / Lethal) - Intervention (co-tank mitigation)")
            .UseCommand("mit.ally.intervention");
        plan.OnMechanic("p4_40285_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 真夜舞蹈（第二段致命物理死刑开铁壁）", "P4 Somber Dance (Physical Tankbuster / Lethal) - Rampart (20% personal mitigation)")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_40250_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 无尽顿悟（死亡轮回后致命AOE开神圣幕帘）", "P4 Morn Afah (Magical Raidwide / Lethal) - Divine Veil (party shield)")
            .UseCommand("mit.party.divine_veil")
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_40298_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 时间结晶（二运开场致命全屏AOE交雪仇）", "P4 Crystallize Time (Magical Raidwide / Lethal) - Reprisal (party mitigation) [opener]")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_40241_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 圣龙气息（二运支援搭档交干预）", "P4 Longing of the Lost (Magical Tankbuster / High) - Intervention (co-tank mitigation) [3 hits]")
            .UseCommand("mit.ally.intervention");
        plan.OnMechanic("p4_40241_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 圣龙气息（二运致命魔法死刑交圣盾阵）", "P4 Longing of the Lost (Magical Tankbuster / Lethal) - Holy Sheltron (personal mitigation) [2 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p4_40229_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 神圣之翼（二运击退前开亲疏自行）", "P4 Hallowed Wings (Magical Knockback / Medium) - Arm's Length (knockback immunity)")
            .UseCommand("util.anti_kb");
        plan.OnMechanic("p4_40250_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 无尽顿悟（双体收尾致命全屏AOE交雪仇）", "P4 Morn Afah (Magical Raidwide / Lethal) - Reprisal (party mitigation) [finale]")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
    }
}
