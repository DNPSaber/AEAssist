using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Paladin;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 49682, 57682);
        plan.HoldBurstWindow("p3", 64618, 84311);

        plan.OnMechanic("p3_26811_1", TimelineAnchor.Impact, leadMs: 1114, windowMs: 2000)
            .Note("P3 攻击（双龙眼开场高伤死刑交圣盾阵）", "P3 attack (Physical Tankbuster / High) - Holy Sheltron (personal mitigation) [opener, tank swap, 4 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p3_26810_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 苦闷怒嚎（开场全屏高伤AOE开神圣幕帘）", "P3 Resentment (Magical Raidwide / High) - Divine Veil (party shield) [opener]")
            .UseCommand("mit.party.divine_veil")
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_26811_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 攻击（双龙眼平A高压段开铁壁）", "P3 attack (Physical Tankbuster / Low) - Rampart (20% personal mitigation)")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_26817_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 核爆灾祸（撞球全团高伤AOE交雪仇，兼顾耀星）", "P3 Flare Nova (Magical Multi-Hit / High) - Reprisal (party mitigation) [3 hits]")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_26820_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 幻象冲（第一发拉线死刑交圣盾阵）", "P3 Mirage Dive (Physical Tankbuster / High) - Holy Sheltron (personal mitigation) [3 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p3_26811_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 攻击（物理平A开壁垒）", "P3 attack (Physical Tankbuster / Low) - Bulwark (guaranteed block)")
            .UseCommand("mit.self.bulwark")
            .Confirm("bulwark", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_26820_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 幻象冲（第三发拉线死刑交圣盾阵）", "P3 Mirage Dive (Physical Tankbuster / High) - Holy Sheltron (personal mitigation) [3 hits]")
            .UseCommand("mit.self.sheltron");
    }
}
