using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex75.Gunbreaker;

/// <summary>
/// 恩欧歼殛战 P2（虚无转场与暗影）绝枪战士脚本。
/// </summary>
public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 15395, 23395);
        plan.AllowBurstWindow("p2", 75395, 82270);

        plan.OnMechanic("p2_49982_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("虚无大冲击 (TankBuster/Magical/Low) - 刚玉之心", "P2 Looming Emptiness (Magical Tankbuster / Low) - Heart of Corundum (personal mitigation)")
            .UseCommand("mit.self.heart_of_corundum")
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_50016_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("分身强化死刑 (TankBuster/Magical/Low) - 大星云", "P2 Enhanced Vitality III (Magical Tankbuster / Low) - Great Nebula (major personal mitigation) [4 hits]")
            .UseCommand("mit.self.nebula")
            .Confirm("nebula", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_50023_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("恶魔之瞳 (TankBuster/Magical/Low) - 铁壁", "P2 Demon Eye (Magical Tankbuster / Low) - Rampart (20% personal mitigation)")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_50016_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("分身强化死刑 (TankBuster/Magical/Low) - 超火流星无敌", "P2 Enhanced Vitality III (Magical Tankbuster / Low) - Superbolide (invuln)")
            .UseCommand("mit.self.superbolide");
        plan.OnMechanic("p2_50753_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("双线攻击死刑 (TankBuster/Magical/Low) - 极光", "P2 Attack (Magical Tankbuster / Low) - Aurora (regen) [2 hits]")
            .UseCommand("mit.self.aurora")
            .Confirm("aurora", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_50751_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("双线攻击死刑 (TankBuster/Magical/Low) - 刚玉之心", "P2 Attack (Magical Tankbuster / Low) - Heart of Corundum (personal mitigation) [2 hits]")
            .UseCommand("mit.self.heart_of_corundum")
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);
    }
}
