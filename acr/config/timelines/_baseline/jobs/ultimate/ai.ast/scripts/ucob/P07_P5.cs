using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.Astrologian;

public sealed class P07_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 70106, 90106);
        plan.AllowBurstWindow("p5", 190106, 210106);

        plan.OnMechanic("p5", "p5_9964_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P5 无尽顿悟 · 中间学派（Lv80+，70级同步不可用）", "[H1] P5 Morn Afah - Neutral Sect (Lv80+, unavailable at Lv70 sync)")
            .UseCommand("mit.party.neutral_sect")
            .RetryUntilWindowEnd()
            .Confirm("neutral-sect", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5", "p5_9964_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P5 无尽顿悟 · 命运之轮10%减伤（Lv58）", "[H1] P5 Morn Afah - Collective Unconscious (Lv58)")
            .UseCommand("mit.party.collective_unconscious")
            .RetryUntilWindowEnd()
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5", "p5_9964_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P5 无尽顿悟 · 命运之轮10%减伤（Lv58）", "[H1] P5 Morn Afah - Collective Unconscious (Lv58)")
            .UseCommand("mit.party.collective_unconscious")
            .RetryUntilWindowEnd()
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5", "p5_9964_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P5 无尽顿悟 · 中间学派（Lv80+，70级同步不可用）", "[H2] P5 Morn Afah - Neutral Sect (Lv80+, unavailable at Lv70 sync)")
            .UseCommand("mit.party.neutral_sect")
            .RetryUntilWindowEnd()
            .Confirm("neutral-sect", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5", "p5_9964_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P5 无尽顿悟 · 中间学派（Lv80+，70级同步不可用）", "[H2] P5 Morn Afah - Neutral Sect (Lv80+, unavailable at Lv70 sync)")
            .UseCommand("mit.party.neutral_sect")
            .RetryUntilWindowEnd()
            .Confirm("neutral-sect", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5", "p5_9964_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P5 无尽顿悟 · 命运之轮10%减伤（Lv58）", "[H2] P5 Morn Afah - Collective Unconscious (Lv58)")
            .UseCommand("mit.party.collective_unconscious")
            .RetryUntilWindowEnd()
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5", "p5_9964_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P5 无尽顿悟 · 命运之轮10%减伤（Lv58）", "[H2] P5 Morn Afah - Collective Unconscious (Lv58)")
            .UseCommand("mit.party.collective_unconscious")
            .RetryUntilWindowEnd()
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5", "p5_9964_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P5 无尽顿悟 · 大宇宙（Lv90+，70级同步不可用）", "[H1] P5 Morn Afah - Macrocosmos (Lv90+, unavailable at Lv70 sync)")
            .Run(TryCastMacrocosmos);

        plan.OnMechanic("p5", "p5_9962_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P5 死亡轮回 · 擢升（Lv86+，70级同步不可用）", "[H1] P5 Akh Morn - Exaltation [target=mt] (Lv86+)")
            .UseCommand("mit.ally.exaltation", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd()
            .Confirm("exaltation", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5", "p5_9962_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P5 死亡轮回 · 擢升（Lv86+，70级同步不可用）", "[H2] P5 Akh Morn - Exaltation [target=st] (Lv86+)")
            .UseCommand("mit.ally.exaltation", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd()
            .Confirm("exaltation", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5", "p5_9962_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P5 死亡轮回 · 擢升（Lv86+，70级同步不可用）", "[H1] P5 Akh Morn - Exaltation [target=mt] (Lv86+)")
            .UseCommand("mit.ally.exaltation", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd()
            .Confirm("exaltation", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5", "p5_9962_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P5 死亡轮回 · 擢升（Lv86+，70级同步不可用）", "[H2] P5 Akh Morn - Exaltation [target=st] (Lv86+)")
            .UseCommand("mit.ally.exaltation", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd()
            .Confirm("exaltation", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5", "p5_9962_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P5 死亡轮回 · 天星交错（Lv74+，70级同步不可用）", "[H1] P5 Akh Morn - Celestial Intersection [target=mt] (Lv74+)")
            .UseCommand("mit.ally.celestial_intersection", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd()
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5", "p5_9962_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P5 死亡轮回 · 天星交错（Lv74+，70级同步不可用）", "[H2] P5 Akh Morn - Celestial Intersection [target=st] (Lv74+)")
            .UseCommand("mit.ally.celestial_intersection", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd()
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5", "p5_9962_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P5 死亡轮回 · 天星交错（Lv74+，70级同步不可用）", "[H1] P5 Akh Morn - Celestial Intersection [target=mt] (Lv74+)")
            .UseCommand("mit.ally.celestial_intersection", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd()
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5", "p5_9962_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P5 死亡轮回 · 天星交错（Lv74+，70级同步不可用）", "[H2] P5 Akh Morn - Celestial Intersection [target=st] (Lv74+)")
            .UseCommand("mit.ally.celestial_intersection", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd()
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5", "p5_9962_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P5 死亡轮回 · 天星交错（Lv74+，70级同步不可用）", "[H1] P5 Akh Morn - Celestial Intersection [target=mt] (Lv74+)")
            .UseCommand("mit.ally.celestial_intersection", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd()
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5", "p5_9962_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P5 死亡轮回 · 天星交错（Lv74+，70级同步不可用）", "[H2] P5 Akh Morn - Celestial Intersection [target=st] (Lv74+)")
            .UseCommand("mit.ally.celestial_intersection", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd()
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5", "p5_9962_4", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P5 死亡轮回 · 天星交错（Lv74+，70级同步不可用）", "[H1] P5 Akh Morn - Celestial Intersection [target=mt] (Lv74+)")
            .UseCommand("mit.ally.celestial_intersection", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd()
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5", "p5_9962_4", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P5 死亡轮回 · 天星交错（Lv74+，70级同步不可用）", "[H2] P5 Akh Morn - Celestial Intersection [target=st] (Lv74+)")
            .UseCommand("mit.ally.celestial_intersection", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd()
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);
    }

    private static void TryCastMacrocosmos(in CombatFrame frame, ITimelineJobContext ctx)
    {
        ctx.InvokeCommand("mit.party.macrocosmos");
    }
}
