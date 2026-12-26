using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Astrologian;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2", "fire-end");

        plan.HoldBurstWindow("p2", 0, 13525);
        plan.AllowBurstWindow("p2", 13525, 33525);

        plan.OnMechanic("p2", "p2_11102_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 地狱之火炎 · 命运之轮", "[H1] Hellfire - Collective Unconscious")
            .UseCommand("mit.party.collective_unconscious")
            .RetryUntilWindowEnd()
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2", "p2_11094_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 烈焰焚烧 · 擢升 (MT) (Lv86+)", "[H1] Incinerate - Exaltation (mt) (Lv86+)")
            .UseCommand("mit.ally.exaltation", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2", "p2_11094_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 烈焰焚烧 · 天星交错 (MT) (Lv74+)", "[H1] Incinerate - Celestial Intersection (mt) (Lv74+)")
            .UseCommand("mit.ally.celestial_intersection", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2", "p2_11099_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 灼热咆哮 · 天星交错 (ST) (Lv74+)", "[H1] Inferno Howl - Celestial Intersection (st) (Lv74+)")
            .UseCommand("mit.ally.celestial_intersection", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2", "p2_11102_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 地狱之火炎 · 命运之轮", "[H2] Hellfire - Collective Unconscious")
            .UseCommand("mit.party.collective_unconscious")
            .RetryUntilWindowEnd()
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2", "p2_11094_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 烈焰焚烧 · 擢升 (MT) (Lv86+)", "[H2] Incinerate - Exaltation (mt) (Lv86+)")
            .UseCommand("mit.ally.exaltation", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2", "p2_11094_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 烈焰焚烧 · 天星交错 (MT) (Lv74+)", "[H2] Incinerate - Celestial Intersection (mt) (Lv74+)")
            .UseCommand("mit.ally.celestial_intersection", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2", "p2_11099_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 灼热咆哮 · 天星交错 (ST) (Lv74+)", "[H2] Inferno Howl - Celestial Intersection (st) (Lv74+)")
            .UseCommand("mit.ally.celestial_intersection", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2", "p2_11095_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 火神爆裂 · 沉稳咏唱防击退", "[H1] Vulcan Burst - Surecast (anti-KB)")
            .UseCommand("util.anti_kb");
        plan.OnMechanic("p2", "p2_11095_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 火神爆裂 · 沉稳咏唱防击退", "[H2] Vulcan Burst - Surecast (anti-KB)")
            .UseCommand("util.anti_kb");
    }
}
