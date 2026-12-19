using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Warrior;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1", "p1-end");

        plan.AllowBurstWindow("p1", 5000, 20000);
        plan.AllowBurstWindow("p1", 65000, 73000);
        plan.HoldBurstWindow("p1-end", 0, 3384);
        plan.AllowBurstWindow("p1-end", 3384, 4586);

        plan.OnMechanic("p1_31741_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P1 攻击（开场接怪平A开原初的血气）", "P1 Attack (Physical Tankbuster / High) - Bloodwhetting (personal mitigation & heal) [opener, tank swap, 3 hits]")
            .UseCommand("mit.self.bloodwhetting")
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_31498_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 冲击波（连线塔阶段致命死刑开铁壁）", "P1 Blaster (Magical Tankbuster / Lethal) - Rampart (20% personal mitigation) [2 hits]")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_31498_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P1 冲击波（连线塔阶段致命死刑补原初的血气）", "P1 Blaster (Magical Tankbuster / Lethal) - Bloodwhetting (personal mitigation & heal) [2 hits]")
            .UseCommand("mit.self.bloodwhetting")
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_31498_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 冲击波（二段连线致命死刑开战栗抬血线）", "P1 Blaster (Magical Tankbuster / Lethal) - Thrill of Battle (max HP & healing boost) [2 hits]")
            .UseCommand("mit.self.thrill")
            .Confirm("thrill-of-battle", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_31498_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P1 冲击波（二段连线致命死刑开死斗硬吃）", "P1 Blaster (Magical Tankbuster / Lethal) - Holmgang (invuln) [2 hits]")
            .UseCommand("mit.self.holmgang");
        plan.OnMechanic("p1_31503_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 大功率波动炮P（全团AOE交雪仇）", "P1 Condensed Wave Cannon Kyrios (Magical Raidwide / High) - Reprisal (party mitigation) [2 hits]")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_31504_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P1 扩散波动炮P（狂暴前致命死刑开原初的血气）", "P1 Diffuse Wave Cannon Kyrios (Magical Tankbuster / Lethal) - Bloodwhetting (personal mitigation & heal) [2 hits]")
            .UseCommand("mit.self.bloodwhetting");
    }
}
