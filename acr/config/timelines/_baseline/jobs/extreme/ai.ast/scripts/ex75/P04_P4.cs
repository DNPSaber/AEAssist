using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex75.Astrologian;

public sealed class P04_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 49530, 69530);

        plan.OnMechanic("p4_49985_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("聚能波动 (TankBuster/Medium) · 耀星威光单保", "P4 Passage of Naught (Magical Tankbuster / Medium) - Exaltation (single-target mitigation)")
            .UseCommand("mit.ally.exaltation")
            .Confirm("exaltation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_49937_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("死刑平A (TankBuster/Medium) · 天星交错单保", "P4 Attack (Magical Tankbuster / Medium) - Celestial Intersection (single-target shield) [2 hits]")
            .UseCommand("mit.ally.celestial_intersection")
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);
    }
}
