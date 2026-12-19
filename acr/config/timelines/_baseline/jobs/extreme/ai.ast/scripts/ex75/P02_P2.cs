using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex75.Astrologian;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 74895, 82270);

        plan.OnMechanic("p2_49982_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("虚无大冲击 (TankBuster/Low) · 耀星威光单保", "P2 Looming Emptiness (Magical Tankbuster / Low) - Exaltation (single-target mitigation)")
            .UseCommand("mit.ally.exaltation");
        plan.OnMechanic("p2_50016_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("小怪死刑 (TankBuster/Low) · 天星交错单保", "P2 Enhanced Vitality III (Magical Tankbuster / Low) - Celestial Intersection (single-target shield) [4 hits]")
            .UseCommand("mit.ally.celestial_intersection")
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_50016_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("小怪死刑 (TankBuster/Low) · 天星交错单保", "P2 Enhanced Vitality III (Magical Tankbuster / Low) - Celestial Intersection (single-target shield) [2 hits]")
            .UseCommand("mit.ally.celestial_intersection")
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);
    }
}
