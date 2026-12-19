using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Tea.Gunbreaker;

public sealed class P04_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.HoldBurstWindow("p4", 8_833, 68_430);
        plan.AllowBurstWindow("p4", 68_430, 83_430);

        plan.OnMechanic("p4", "p4_19080_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P4 结晶破碎（时空潜行上天期间交石之心）", "P4 Tetrashatter (Magical Tankbuster / Low) - Heart of Corundum (personal mitigation)")
            .UseCommand("mit.self.heart_of_corundum");

        plan.OnMechanic("p4", "p4_18506_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P4 超级跳跃（落地踩点死刑开超火流星）", "P4 Super Jump (Physical Tankbuster / High) - Superbolide (invuln) [post-retarget]")
            .UseCommand("mit.self.superbolide");

        plan.OnMechanic("p4", "p4_19072_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 神罚射线（致命魔法死刑交极光抬血）", "P4 Chastening Heat (Magical Tankbuster / Lethal) - Aurora (regen)")
            .UseCommand("mit.self.aurora")
            .Confirm("aurora", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4", "p4_19072_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P4 神罚射线（致命魔法死刑叠石之心）", "P4 Chastening Heat (Magical Tankbuster / Lethal) - Heart of Corundum (personal mitigation)")
            .UseCommand("mit.self.heart_of_corundum")
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4", "p4_19074_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 圣炎（致命魔法死刑交铁壁）", "P4 Divine Spear (Magical Tankbuster / Lethal) - Rampart (20% personal mitigation) [tank swap, 3 hits]")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4", "p4_19074_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P4 圣炎（致命魔法死刑叠极光）", "P4 Divine Spear (Magical Tankbuster / Lethal) - Aurora (regen) [tank swap, 3 hits]")
            .UseCommand("mit.self.aurora")
            .Confirm("aurora", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4", "p4_18517_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P4 激光战轮（次元断绝击退开亲疏自行）", "P4 Eye of the Chakram (Physical Knockback / Medium) - Arm's Length (knockback immunity)")
            .UseCommand("util.anti_kb");

        plan.OnMechanic("p4", "p4_18506_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 超级跳跃 #2（引导死刑交星云）", "P4 Super Jump (Physical Tankbuster / Low) - Great Nebula (major personal mitigation)")
            .UseCommand("mit.self.nebula");

        plan.OnMechanic("p4", "p4_18535_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P4 罪恶感（连线承伤交石之心）", "P4 Repentance (Magical Tankbuster / Medium) - Heart of Corundum (personal mitigation) [2 hits]")
            .UseCommand("mit.self.heart_of_corundum");

        plan.OnMechanic("p4", "p4_19075_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 百万神圣 #1（致命全屏AOE交雪仇）", "P4 Mega Holy (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4", "p4_18812_6", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P4 攻击 #6（双百万神圣之间补极光自保）", "P4 Attack (Physical Tankbuster / Low) - Aurora (regen) [2 hits]")
            .UseCommand("mit.self.aurora")
            .Confirm("aurora", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4", "p4_19075_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 百万神圣 #2（连续致命魔法AOE交光之心）", "P4 Mega Holy (Magical Raidwide / Lethal) - Heart of Light (party magic mitigation)")
            .UseCommand("mit.party.heart_of_light")
            .Confirm("heart-of-light", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4", "p4_18812_7", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P4 攻击 #7（尾段平A交石之心）", "P4 Attack (Physical Tankbuster / Low) - Heart of Corundum (personal mitigation) [finale, 2 hits]")
            .UseCommand("mit.self.heart_of_corundum")
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);
    }
}
