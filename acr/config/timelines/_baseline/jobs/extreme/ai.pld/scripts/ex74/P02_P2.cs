using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex74.Paladin;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 0, 5852);

        plan.OnMechanic("p2_45716_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("炮塔阶段高频伤害 b294 (TankBuster/Low) · 圣盾阵自保", "P2 unknown_b294 (Magical Tankbuster / Low) - Holy Sheltron (personal mitigation) [2 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p2_45716_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("炮塔阶段高频伤害 b294 (TankBuster/Low) · 圣盾阵自保", "P2 unknown_b294 (Magical Tankbuster / Low) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p2_45716_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("炮塔阶段高频伤害 b294 (TankBuster/Low) · 干预支援搭档", "P2 unknown_b294 (Magical Tankbuster / Low) - Intervention (co-tank mitigation)")
            .UseCommand("mit.ally.intervention");
    }
}
