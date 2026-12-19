using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Paladin;

public sealed class P04_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3", "p3-end");

        plan.AllowBurstWindow("p3", 41977, 49977);
        plan.AllowBurstWindow("p3", 104071, 119071);

        plan.OnMechanic("p3_31573_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 你好，世界（开场致命全屏AOE开武装戍卫）", "P3 Hello, World (Magical Raidwide / Lethal) - Passage of Arms (party mitigation) [opener]")
            .UseCommand("mit.party.passage_of_arms")
            .Confirm("passage-of-arms", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_31744_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 攻击（第一轮死刑前平A交圣盾阵）", "P3 Attack (Physical Tankbuster / High) - Holy Sheltron (personal mitigation) [tank swap, 4 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p3_31574_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 严重错误：同步（第一轮连线高伤AOE交雪仇）", "P3 Critical Synchronization Bug (Magical Raidwide / High) - Reprisal (party mitigation) [2 hits]")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_31583_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 潜在错误：下溢（分摊点名开铁壁）", "P3 Cascading Latent Defect (Magical Tankbuster / Low) - Rampart (20% personal mitigation) [2 hits]")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_31744_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 攻击（第二轮物理平A开壁垒）", "P3 Attack (Physical Tankbuster / High) - Bulwark (guaranteed block) [tank swap, 3 hits]")
            .UseCommand("mit.self.bulwark")
            .Confirm("bulwark", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_31583_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 潜在错误：下溢（第二轮分摊点名开警戒）", "P3 Cascading Latent Defect (Magical Tankbuster / Low) - Guardian (major personal mitigation) [2 hits]")
            .UseCommand("mit.self.sentinel")
            .Confirm("sentinel", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_31744_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 攻击（第三轮物理平A交圣盾阵）", "P3 Attack (Physical Tankbuster / Medium) - Holy Sheltron (personal mitigation) [3 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p3_31574_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 严重错误：同步（第三轮连线AOE开神圣幕帘）", "P3 Critical Synchronization Bug (Magical Raidwide / Medium) - Divine Veil (party shield) [2 hits]")
            .UseCommand("mit.party.divine_veil")
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_31744_5", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 攻击（第四轮后物理平A交圣盾阵）", "P3 Attack (Physical Tankbuster / High) - Holy Sheltron (personal mitigation) [tank swap, 4 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p3_31588_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 严重错误（小电视前致命全屏AOE交雪仇）", "P3 Critical Error (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_31744_7", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 攻击（收尾物理平A交圣盾阵）", "P3 Attack (Physical Tankbuster / Medium) - Holy Sheltron (personal mitigation) [finale]")
            .UseCommand("mit.self.sheltron");
    }
}
