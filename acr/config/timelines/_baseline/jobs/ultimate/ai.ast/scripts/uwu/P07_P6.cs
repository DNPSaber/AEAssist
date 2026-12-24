using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Astrologian;

public sealed class P07_P6Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p6");

        plan.AllowBurstWindow("p6", 0, 3212);

        plan.OnMechanic("p6_11137_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 二运·以太炸弹（二运第一轮撞球死刑交天星交错）", "P6 Aetheroplasm (Magical Tankbuster / High) - Celestial Intersection (single-target shield)")
            .UseCommand("mit.ally.celestial_intersection")
            .RetryUntilWindowEnd()
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_11131_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 二运·追踪射线（二运末尾射线交天星交错）", "P6 Homing Lasers (Magical Tankbuster / Low) - Celestial Intersection (single-target shield)")
            .UseCommand("mit.ally.celestial_intersection")
            .RetryUntilWindowEnd()
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);
    }
}
