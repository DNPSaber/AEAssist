using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Tea.Warrior;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 20000);
        plan.AllowBurstWindow("p1", 65000, 73000);
        plan.AllowBurstWindow("p1", 125000, 140000);

        plan.OnMechanic("p1_18808_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P1 攻击（开场接怪平A开原初的勇猛）", "P1 Attack (Physical Tankbuster / High) - Bloodwhetting (personal mitigation & heal) [opener, tank swap]")
            .UseCommand("mit.self.bloodwhetting")
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_18864_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 流体摆动（顺劈死刑开铁壁）", "P1 Fluid Swing (Physical Tankbuster / High) - Rampart (20% personal mitigation)")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_18808_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 攻击（手部出现双T高压开复仇）", "P1 Attack (Physical Tankbuster / High) - Damnation (major personal mitigation) [tank swap]")
            .UseCommand("mit.self.vengeance")
            .Confirm("vengeance", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_18808_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P1 攻击（双目标平A死刑开死斗硬吃）", "P1 Attack (Physical Tankbuster / High) - Holmgang (invuln) [tank swap]")
            .UseCommand("mit.self.holmgang");
        plan.OnMechanic("p1_18809_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P1 攻击（均分后平A开原初的勇猛）", "P1 Attack (Physical Tankbuster / High) - Bloodwhetting (personal mitigation & heal) [tank swap]")
            .UseCommand("mit.self.bloodwhetting")
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_18870_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 万变水波（致命全团扇形交雪仇）", "P1 Protean Wave (Magical Multi-Hit / Lethal) - Reprisal (party mitigation) [3 hits]")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_18809_4", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 攻击（水波后平A开战栗抬血线）", "P1 Attack (Physical Tankbuster / High) - Thrill of Battle (max HP & healing boost) [tank swap]")
            .UseCommand("mit.self.thrill")
            .Confirm("thrill-of-battle", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_18808_7", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P1 攻击（麻将前双T平A开原初的勇猛）", "P1 Attack (Physical Tankbuster / High) - Bloodwhetting (personal mitigation & heal) [tank swap]")
            .UseCommand("mit.self.bloodwhetting")
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_18470_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 倾泻（二次致命全团AOE交摆脱护盾）", "P1 Cascade (Magical Raidwide / Lethal) - Shake It Off (party shield)")
            .UseCommand("mit.party.shake_it_off")
            .Confirm("shake-it-off", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_18484_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 阿尔法之剑（麻将阶段击退开亲疏自行）", "P1 Alpha Sword (Physical Knockback / Medium) - Arm's Length (knockback immunity)")
            .UseCommand("util.anti_kb")
            .Confirm("arms-length", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_19279_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 超级摧毁者冲击（麻将收尾开战栗抬血线）", "P1 Super Blassty Charge (Physical Tankbuster / Medium) - Thrill of Battle (max HP & healing boost) [finale]")
            .UseCommand("mit.self.thrill")
            .Confirm("thrill-of-battle", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_18810_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 攻击（P2双BOSS落地开铁壁）", "P1 Attack (Physical Tankbuster / High) - Rampart (20% personal mitigation) [post-retarget, tank swap]")
            .UseCommand("mit.self.rampart");
        plan.OnMechanic("p1_18811_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P1 攻击（P2双BOSS落地补原初的勇猛）", "P1 Attack (Physical Tankbuster / High) - Bloodwhetting (personal mitigation & heal) [post-retarget, tank swap, 2 hits]")
            .UseCommand("mit.self.bloodwhetting");
    }
}
