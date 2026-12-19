using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Paladin;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.HoldBurstWindow("p2", 0, 3384);
        plan.AllowBurstWindow("p2", 3384, 18384);
        plan.AllowBurstWindow("p2", 123384, 138384);

        plan.OnMechanic("p2_32362_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 太阳射线（双T连发死刑开神圣领域无敌单吃）", "P2 Solar Ray (Magical Tankbuster / Lethal) - Hallowed Ground (invuln)")
            .UseCommand("mit.self.hallowed_ground");
        plan.OnMechanic("p2_32363_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 太阳射线（支援搭档交干预）", "P2 Solar Ray (Magical Tankbuster / Lethal) - Intervention (co-tank mitigation)")
            .UseCommand("mit.ally.intervention");
        plan.OnMechanic("p2_31742_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 攻击（双体高压平A开铁壁）", "P2 Attack (Physical Tankbuster / High) - Rampart (20% personal mitigation) [tank swap, 3 hits]")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_31534_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 能量放出（协同运动会点名交圣盾阵）", "P2 Discharger (Magical Tankbuster / Low) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p2_31743_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 攻击（落地高伤平A交圣盾阵）", "P2 Attack (Magical Tankbuster / High) - Holy Sheltron (personal mitigation) [post-retarget, tank swap, 5 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p2_31742_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 攻击（落地高伤平A开警戒）", "P2 Attack (Physical Tankbuster / High) - Guardian (major personal mitigation) [post-retarget, tank swap]")
            .UseCommand("mit.self.sentinel")
            .Confirm("sentinel", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_31528_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 盾连击S（二运物理冲锋点名交圣盾阵）", "P2 Beyond Defense (Physical Tankbuster / Low) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p2_31538_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 欧米茄陨石流星（致命全团连击交雪仇）", "P2 Optimized Meteor (Magical Multi-Hit / Lethal) - Reprisal (party mitigation) [3 hits]")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_31524_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 宇宙记忆（转P3致命全屏AOE开神圣幕帘）", "P2 Cosmo Memory (Magical Raidwide / Lethal) - Divine Veil (party shield)")
            .UseCommand("mit.party.divine_veil")
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);
    }
}
