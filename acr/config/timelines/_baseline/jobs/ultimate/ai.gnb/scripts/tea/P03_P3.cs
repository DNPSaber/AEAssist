using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Tea.Gunbreaker;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.OnMechanic("p3", "p3_19072_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 神罚射线（开场致命死刑交铁壁）", "P3 Chastening Heat (Magical Tankbuster / Lethal) - Rampart (20% personal mitigation) [opener, tank swap]")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3", "p3_19072_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P3 神罚射线（开场致命死刑叠石之心）", "P3 Chastening Heat (Magical Tankbuster / Lethal) - Heart of Corundum (personal mitigation) [opener, tank swap]")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3", "p3_19074_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 圣炎（后续致命死刑交星云）", "P3 Divine Spear (Magical Tankbuster / Lethal) - Great Nebula (major personal mitigation) [tank swap, 3 hits]")
            .UseCommand("mit.self.nebula")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3", "p3_19074_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P3 圣炎（后续致命死刑叠极光抬血）", "P3 Divine Spear (Magical Tankbuster / Lethal) - Aurora (regen) [tank swap, 3 hits]")
            .UseCommand("mit.self.aurora")
            .RetryUntilWindowEnd();
    }
}
