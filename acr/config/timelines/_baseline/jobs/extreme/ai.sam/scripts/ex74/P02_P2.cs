using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex74.Samurai;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 0, 5852);

        plan.OnMechanic("p2_45716_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("炮塔交叉期魔法攻击 (TankBuster/Low) - 天眼通自保，保留 P3 转场 CD", "P2 unknown_b294 (Magical Tankbuster / Low) - Tengentsu (personal mitigation) [intermission, 2 hits]")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
    }
}
