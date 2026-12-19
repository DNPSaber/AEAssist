using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex74.Astrologian;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 4500, 24500);

        plan.OnMechanic("p1_45716_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("死刑平A连击 (TankBuster/Low) · 耀星威光单保", "P1 unknown_b294 (Magical Tankbuster / Low) - Exaltation (single-target mitigation) [3 hits]")
            .UseCommand("mit.ally.exaltation")
            .Confirm("exaltation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_45716_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("死刑平A连击 (TankBuster/Low) · 天星交错单保", "P1 unknown_b294 (Magical Tankbuster / Low) - Celestial Intersection (single-target shield)")
            .UseCommand("mit.ally.celestial_intersection")
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_45670_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("超增压急行 (Knockback/Medium) · 沉稳咏唱防击退", "P1 Dead Man's Express (Physical Knockback / Medium) - Surecast (knockback immunity)")
            .UseCommand("util.anti_kb")
            .Confirm("surecast", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_45680_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("无控急行 (Raidwide/Lethal) · 命运之轮团减", "P1 Unlimited Express (Physical Raidwide / Lethal) - Collective Unconscious (party mitigation & regen)")
            .UseCommand("mit.party.collective_unconscious")
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_45716_5", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("转场前死刑 (TankBuster/Low) · 天星交错单保", "P1 unknown_b294 (Magical Tankbuster / Low) - Celestial Intersection (single-target shield) [pre-intermission]")
            .UseCommand("mit.ally.celestial_intersection");
    }
}
