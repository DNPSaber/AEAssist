using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex74.Astrologian;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.OnMechanic("p2_45716_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("炮塔交叉死刑 (TankBuster/Low) · 天星交错单保", "P2 unknown_b294 (Magical Tankbuster / Low) - Celestial Intersection (single-target shield)")
            .UseCommand("mit.ally.celestial_intersection")
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);
    }
}
