using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex75.DarkKnight;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 15395, 23395);
        plan.AllowBurstWindow("p2", 75395, 82270);

        plan.OnMechanic("p2_50016_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("暗影死刑/普攻 (TankBuster/Magical/Low) · 覆盖奉献", "P2 Enhanced Vitality III (Magical Tankbuster / Low) - Oblation (10% mitigation) [4 hits]")
            .UseCommand("mit.self.oblation")
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_50016_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("魔法死刑/普攻 (TankBuster/Magical/Low) · 覆盖弃暗投明", "P2 Enhanced Vitality III (Magical Tankbuster / Low) - Dark Mind (personal magic mitigation)")
            .UseCommand("mit.self.dark_mind")
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_50753_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("暗影连击普攻 (TankBuster/Magical/Low) · 覆盖铁壁", "P2 Attack (Magical Tankbuster / Low) - Rampart (20% personal mitigation) [2 hits]")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_50016_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("暗影四连死刑 (TankBuster/Magical/Low) · 覆盖暗影墙", "P2 Enhanced Vitality III (Magical Tankbuster / Low) - Shadowed Vigil (major personal mitigation) [4 hits]")
            .UseCommand("mit.self.shadow_wall")
            .Confirm("shadow-wall", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_50753_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("暗影连击普攻 (TankBuster/Magical/Low) · 覆盖行尸走肉", "P2 Attack (Magical Tankbuster / Low) - Living Dead (invuln) [2 hits]")
            .UseCommand("mit.self.living_dead");
    }
}
