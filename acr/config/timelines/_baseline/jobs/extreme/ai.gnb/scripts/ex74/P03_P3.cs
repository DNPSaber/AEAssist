using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex74.Gunbreaker;

/// <summary>
/// 格莱杨拉波尔歼殛战 P3（雷击与幽灵列车）绝枪战士脚本。
/// </summary>
public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.HoldBurstWindow("p3", 28344, 34163);
        plan.AllowBurstWindow("p3", 34163, 49163);
        plan.AllowBurstWindow("p3", 91778, 99778);
        plan.AllowBurstWindow("p3", 154163, 164075);

        plan.OnMechanic("p3_45715_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 3000)
            .Note("雷电爆发 (TankBuster/Magical/Lethal) - 大星云", "P3 Lightning Burst (Magical Tankbuster / Lethal) - Great Nebula (major personal mitigation) [2 hits]")
            .UseCommand("mit.self.nebula")
            .Confirm("nebula", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_45715_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("雷电爆发 (TankBuster/Magical/Lethal) - 刚玉之心", "P3 Lightning Burst (Magical Tankbuster / Lethal) - Heart of Corundum (personal mitigation) [2 hits]")
            .UseCommand("mit.self.heart_of_corundum")
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_45680_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("无控急行 (Raidwide/Physical/Lethal) - 雪仇全团物理减伤", "P3 Unlimited Express (Physical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_45716_3", TimelineAnchor.Impact, leadMs: 0, windowMs: 2000)
            .Note("魔导平A死刑 (TankBuster/Magical/Medium) - 极光（离场后立即开启）", "P3 unknown_b294 (Magical Tankbuster / Medium) - Aurora (regen)")
            .UseCommand("mit.self.aurora")
            .Confirm("aurora", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_45715_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("雷电爆发 (TankBuster/Magical/Lethal) - 铁壁", "P3 Lightning Burst (Magical Tankbuster / Lethal) - Rampart (20% personal mitigation) [2 hits]")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_45715_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("雷电爆发 (TankBuster/Magical/Lethal) - 刚玉之心", "P3 Lightning Burst (Magical Tankbuster / Lethal) - Heart of Corundum (personal mitigation) [2 hits]")
            .UseCommand("mit.self.heart_of_corundum")
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_45693_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("以太射线 (TankBuster/Magical/Low) - 刚玉之心", "P3 Aetherial Ray (Magical Tankbuster / Low) - Heart of Corundum (personal mitigation)")
            .UseCommand("mit.self.heart_of_corundum")
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_45645_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("无尽狂奔 (Raidwide/Physical/Lethal) - 雪仇全团物理减伤", "P3 Runaway Train (Physical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_45716_7", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("魔导平A连续死刑 (TankBuster/Magical/Medium) - 极光覆盖", "P3 unknown_b294 (Magical Tankbuster / Medium) - Aurora (regen)")
            .UseCommand("mit.self.aurora")
            .Confirm("aurora", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_45699_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("冲击波 (Raidwide/Magical/High) - 光之心全团魔法减伤", "P3 Shockwave (Magical Raidwide / High) - Heart of Light (party magic mitigation)")
            .UseCommand("mit.party.heart_of_light")
            .Confirm("heart-of-light", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_45715_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("雷电爆发 (TankBuster/Magical/Lethal) - 铁壁", "P3 Lightning Burst (Magical Tankbuster / Lethal) - Rampart (20% personal mitigation) [2 hits]")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_45715_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("雷电爆发 (TankBuster/Magical/Lethal) - 刚玉之心", "P3 Lightning Burst (Magical Tankbuster / Lethal) - Heart of Corundum (personal mitigation) [2 hits]")
            .UseCommand("mit.self.heart_of_corundum")
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);
    }
}
