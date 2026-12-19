using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex75.Paladin;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 15395, 23395);
        plan.AllowBurstWindow("p2", 75395, 82270);

        plan.OnMechanic("p2_49982_1", TimelineAnchor.Impact, leadMs: 1000, windowMs: 2000)
            .Note("虚无大冲击 (TankBuster/Low) · 圣盾阵自保", "P2 Looming Emptiness (Magical Tankbuster / Low) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p2_50016_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("Enhanced Vitality III (TankBuster/Low) · 圣盾阵自保", "P2 Enhanced Vitality III (Magical Tankbuster / Low) - Holy Sheltron (personal mitigation) [4 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p2_50023_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("恶魔之瞳 (TankBuster/Low) · 圣盾阵自保", "P2 Demon Eye (Magical Tankbuster / Low) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p2_50016_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("Enhanced Vitality III (TankBuster/Low) · 圣盾阵自保", "P2 Enhanced Vitality III (Magical Tankbuster / Low) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p2_50751_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("暗影攻击 (TankBuster/Low) · 圣盾阵自保", "P2 Attack (Magical Tankbuster / Low) - Holy Sheltron (personal mitigation) [2 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p2_50753_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("暗影攻击 (TankBuster/Low) · 守护者大减伤", "P2 Attack (Magical Tankbuster / Low) - Guardian (major personal mitigation) [2 hits]")
            .UseCommand("mit.self.sentinel")
            .Confirm("sentinel", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_50016_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("Enhanced Vitality III (TankBuster/Low) · 铁壁覆盖连续攻击", "P2 Enhanced Vitality III (Magical Tankbuster / Low) - Rampart (20% personal mitigation) [4 hits]")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_50753_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("暗影攻击 (TankBuster/Low) · 圣盾阵自保", "P2 Attack (Magical Tankbuster / Low) - Holy Sheltron (personal mitigation) [2 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p2_50016_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("Enhanced Vitality III (TankBuster/Low) · 圣盾阵自保", "P2 Enhanced Vitality III (Magical Tankbuster / Low) - Holy Sheltron (personal mitigation) [2 hits]")
            .UseCommand("mit.self.sheltron");
    }
}
