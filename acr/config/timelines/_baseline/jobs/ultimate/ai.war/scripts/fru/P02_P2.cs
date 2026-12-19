using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Fru.Warrior;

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

        plan.OnMechanic("p2_40191_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2 四剑斩（开场致命死刑开原初的血气）", "P2 Quadruple Slap (Physical Tankbuster / Lethal) - Bloodwhetting (personal mitigation & heal) [opener, tank swap]")
            .UseCommand("mit.self.bloodwhetting")
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_40197_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 钻石星尘（全团致命AOE交雪仇）", "P2 Diamond Dust (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_40185_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P2 闪光护甲（DD后反镜前开战栗抬血线）", "P2 Shining Armor (Magical Tankbuster / Low) - Thrill of Battle (max HP & healing boost)")
            .UseCommand("mit.self.thrill");
        plan.OnMechanic("p2_40176_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2 攻撃（镜子招后平A开原初的血气）", "P2 Attack (Physical Tankbuster / Medium) - Bloodwhetting (personal mitigation & heal) [2 hits]")
            .UseCommand("mit.self.bloodwhetting")
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_40176_6", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2 攻撃（光之失控前平A开原初的血气）", "P2 Attack (Physical Tankbuster / Medium) - Bloodwhetting (personal mitigation & heal)")
            .UseCommand("mit.self.bloodwhetting")
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_40176_7", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 攻撃（光爆前平A开铁壁）", "P2 Attack (Physical Tankbuster / Medium) - Rampart (20% personal mitigation) [2 hits]")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_40212_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 光之失控（致命全团AOE交雪仇）", "P2 Light Rampant (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_40218_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 光流侵蚀（光爆前连线死刑开复仇）", "P2 Luminous Hammer (Magical Tankbuster / Medium) - Damnation (major personal mitigation) [8 hits]")
            .UseCommand("mit.self.vengeance");
        plan.OnMechanic("p2_40176_8", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2 攻撃（光爆后落地平A开原初的血气）", "P2 Attack (Physical Tankbuster / Medium) - Bloodwhetting (personal mitigation & heal) [post-retarget]")
            .UseCommand("mit.self.bloodwhetting");
        plan.OnMechanic("p2_40333_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 绝对零度（冰柱转场致命AOE交摆脱护盾）", "P2 Absolute Zero (Magical Raidwide / Lethal) - Shake It Off (party shield) [intermission]")
            .UseCommand("mit.party.shake_it_off");
        plan.OnMechanic("p2_40257_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2 严冬射线（击破冰晶阶段开原初的血气）", "P2 Hiemal Ray (Magical Tankbuster / Low) - Bloodwhetting (personal mitigation & heal)")
            .UseCommand("mit.self.bloodwhetting")
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_40226_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 融合光波（P2狂暴前致命AOE交雪仇）", "P2 Junction (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
    }
}
