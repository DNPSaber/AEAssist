using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Tea.Paladin;

public sealed class P04_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.HoldBurstWindow("p4", 8833, 68430);
        plan.AllowBurstWindow("p4", 68430, 83430);

        plan.OnMechanic("p4_18539_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 阿尔法之剑（记忆回廊全团高伤开神圣幕帘）", "P4 Alpha Sword (Physical Multi-Hit / High) - Divine Veil (party shield) [3 hits]")
            .UseCommand("mit.party.divine_veil");
        plan.OnMechanic("p4_18506_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 超级跳跃（记忆回廊末尾死刑交圣盾阵）", "P4 Super Jump (Physical Tankbuster / High) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p4_18812_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 攻击（落地支援搭档交干预）", "P4 Attack (Physical Tankbuster / High) - Intervention (co-tank mitigation) [post-retarget, tank swap, 2 hits]")
            .UseCommand("mit.ally.intervention");
        plan.OnMechanic("p4_19072_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 神罚射线（致命魔法死刑开警戒）", "P4 Chastening Heat (Magical Tankbuster / Lethal) - Guardian (major personal mitigation)")
            .UseCommand("mit.self.sentinel")
            .Confirm("sentinel", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_19072_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 神罚射线（致命魔法死刑叠圣盾阵）", "P4 Chastening Heat (Magical Tankbuster / Lethal) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p4_18812_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 攻击（高伤物理平A开壁垒）", "P4 Attack (Physical Tankbuster / High) - Bulwark (guaranteed block) [tank swap, 2 hits]")
            .UseCommand("mit.self.bulwark")
            .Confirm("bulwark", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_19074_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 圣炎（致命魔法死刑开铁壁）", "P4 Divine Spear (Magical Tankbuster / Lethal) - Rampart (20% personal mitigation) [tank swap, 3 hits]")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_19074_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 圣炎（致命魔法死刑叠圣盾阵）", "P4 Divine Spear (Magical Tankbuster / Lethal) - Holy Sheltron (personal mitigation) [tank swap, 3 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p4_18517_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 激光战轮（次元断绝击退前开亲疏自行）", "P4 Eye of the Chakram (Physical Knockback / Medium) - Arm's Length (knockback immunity)")
            .UseCommand("util.anti_kb");
        plan.OnMechanic("p4_18535_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 罪恶感（次元断绝承伤交圣盾阵）", "P4 Repentance (Magical Tankbuster / Medium) - Holy Sheltron (personal mitigation) [2 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p4_19025_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 净化射线（次元断绝末尾全团分摊开武装戍卫）", "P4 Incinerating Heat (Magical Raidwide / High) - Passage of Arms (party mitigation)")
            .UseCommand("mit.party.passage_of_arms");
        plan.OnMechanic("p4_19075_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 百万神圣（第一发致命全屏AOE交雪仇）", "P4 Mega Holy (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_19075_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 百万神圣（第二发致命全屏AOE开神圣幕帘）", "P4 Mega Holy (Magical Raidwide / Lethal) - Divine Veil (party shield)")
            .UseCommand("mit.party.divine_veil")
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);
    }
}
