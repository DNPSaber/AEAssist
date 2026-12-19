using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex75.DarkKnight;

public sealed class P04_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 50030, 65030);

        plan.OnMechanic("p4_49937_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("三连魔法普攻 (TankBuster/Magical/Low) · 覆盖铁壁（持续覆盖聚能波动）", "P4 Attack (Magical Tankbuster / Low) - Rampart (20% personal mitigation) [3 hits]")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_49937_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("重击普攻 (TankBuster/Magical/Medium) · 覆盖奉献", "P4 Attack (Magical Tankbuster / Medium) - Oblation (10% mitigation) [2 hits]")
            .UseCommand("mit.self.oblation")
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_49937_4", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("魔法普攻 (TankBuster/Magical/Low) · 覆盖弃暗投明", "P4 Attack (Magical Tankbuster / Low) - Dark Mind (personal magic mitigation)")
            .UseCommand("mit.self.dark_mind")
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_49937_5", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("终盘普攻 (TankBuster/Magical/Medium) · 覆盖至黑夜", "P4 Attack (Magical Tankbuster / Medium) - The Blackest Night (personal shield) [finale]")
            .UseCommand("mit.self.blackest_night");
    }
}
