using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Astrologian;

public sealed class P06_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 82235, 99023);

        plan.OnMechanic("p5", "p5_11092_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 寒风之啸 · 命运之轮", "[H1] Mistral Shriek - Collective Unconscious")
            .UseCommand("mit.party.collective_unconscious")
            .RetryUntilWindowEnd()
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5", "p5_11131_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 追踪射线 · 擢升 (MT) (Lv86+)", "[H1] Homing Lasers - Exaltation (mt) (Lv86+)")
            .UseCommand("mit.ally.exaltation", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5", "p5_11129_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 吸附式以太炸弹 · 擢升 (MT) (Lv86+)", "[H1] Viscous Aetheroplasm - Exaltation (mt) (Lv86+)")
            .UseCommand("mit.ally.exaltation", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5", "p5_11131_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 追踪射线 · 天星交错 (MT) (Lv74+)", "[H1] Homing Lasers - Celestial Intersection (mt) (Lv74+)")
            .UseCommand("mit.ally.celestial_intersection", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5", "p5_11129_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 吸附式以太炸弹 · 天星交错 (MT) (Lv74+)", "[H1] Viscous Aetheroplasm - Celestial Intersection (mt) (Lv74+)")
            .UseCommand("mit.ally.celestial_intersection", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5", "p5_11092_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 寒风之啸 · 命运之轮", "[H2] Mistral Shriek - Collective Unconscious")
            .UseCommand("mit.party.collective_unconscious")
            .RetryUntilWindowEnd()
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5", "p5_11131_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 追踪射线 · 擢升 (MT) (Lv86+)", "[H2] Homing Lasers - Exaltation (mt) (Lv86+)")
            .UseCommand("mit.ally.exaltation", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5", "p5_11129_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 吸附式以太炸弹 · 擢升 (MT) (Lv86+)", "[H2] Viscous Aetheroplasm - Exaltation (mt) (Lv86+)")
            .UseCommand("mit.ally.exaltation", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5", "p5_11131_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 追踪射线 · 天星交错 (MT) (Lv74+)", "[H2] Homing Lasers - Celestial Intersection (mt) (Lv74+)")
            .UseCommand("mit.ally.celestial_intersection", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5", "p5_11129_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 吸附式以太炸弹 · 天星交错 (MT) (Lv74+)", "[H2] Viscous Aetheroplasm - Celestial Intersection (mt) (Lv74+)")
            .UseCommand("mit.ally.celestial_intersection", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();
    }
}
