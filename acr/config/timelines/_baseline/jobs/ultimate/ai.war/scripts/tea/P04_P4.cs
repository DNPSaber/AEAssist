using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Tea.Warrior;

public sealed class P04_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.HoldBurstWindow("p4", 8833, 68430);
        plan.AllowBurstWindow("p4", 68430, 83430);

        plan.OnMechanic("p4_19080_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P4 结晶破碎（一运上天前开原初的勇猛）", "P4 Tetrashatter (Magical Tankbuster / Low) - Bloodwhetting (personal mitigation & heal)")
            .UseCommand("mit.self.bloodwhetting");
        plan.OnMechanic("p4_18506_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P4 超级跳跃（落地高伤开战栗抬血线）", "P4 Super Jump (Physical Tankbuster / High) - Thrill of Battle (max HP & healing boost) [post-retarget]")
            .UseCommand("mit.self.thrill");
        plan.OnMechanic("p4_19072_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 神罚射线（一运后致命死刑开铁壁）", "P4 Chastening Heat (Magical Tankbuster / Lethal) - Rampart (20% personal mitigation)")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_19072_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P4 神罚射线（一运后致命死刑补原初的勇猛）", "P4 Chastening Heat (Magical Tankbuster / Lethal) - Bloodwhetting (personal mitigation & heal)")
            .UseCommand("mit.self.bloodwhetting")
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_18517_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P4 激光战轮（二运前击退开亲疏自行）", "P4 Eye of the Chakram (Physical Knockback / Medium) - Arm's Length (knockback immunity)")
            .UseCommand("util.anti_kb");
        plan.OnMechanic("p4_18535_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P4 罪恶感（二运麻将结束开原初的勇猛）", "P4 Repentance (Magical Tankbuster / Medium) - Bloodwhetting (personal mitigation & heal) [2 hits]")
            .UseCommand("mit.self.bloodwhetting");
        plan.OnMechanic("p4_18812_5", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 攻击（二运落地拉怪开复仇）", "P4 Attack (Physical Tankbuster / Low) - Damnation (major personal mitigation) [post-retarget]")
            .UseCommand("mit.self.vengeance")
            .Confirm("vengeance", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_19075_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 百万神圣（双连致命AOE交雪仇）", "P4 Mega Holy (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_18812_7", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P4 攻击（P5转场前平A开原初的勇猛）", "P4 Attack (Physical Tankbuster / Low) - Bloodwhetting (personal mitigation & heal) [pre-intermission, 2 hits]")
            .UseCommand("mit.self.bloodwhetting");
    }
}
