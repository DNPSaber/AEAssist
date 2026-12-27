using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M12S.Astrologian;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 34349, 54349);
        plan.AllowBurstWindow("p2", 154349, 174349);

        plan.OnMechanic("p2_46251_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 分裂灾变 (TankBuster/Magical/Lethal) · 擢升→mt", "[H1] Split Scourge (Magical TankBuster / Lethal) - Exaltation -> mt")
            .UseCommand("mit.ally.exaltation", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd()
            .Confirm("exaltation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_46251_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 分裂灾变 (TankBuster/Magical/Lethal) · 擢升→st", "[H2] Split Scourge (Magical TankBuster / Lethal) - Exaltation -> st")
            .UseCommand("mit.ally.exaltation", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd()
            .Confirm("exaltation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_46295_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 补天之手 (Raidwide/Magical/Lethal) · 命运之轮（H1轴）", "[H1] The Fixer (Magical Raidwide / Lethal) - Collective Unconscious (H1 rotation)")
            .UseCommand("mit.party.collective_unconscious")
            .RetryUntilWindowEnd()
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_46237_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 极饿伸展 (Raidwide/Magical/Lethal) · 命运之轮（H2轴）", "[H2] Ravenous Reach (Magical Raidwide / Lethal) - Collective Unconscious (H2 rotation)")
            .UseCommand("mit.party.collective_unconscious")
            .RetryUntilWindowEnd()
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_46230_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 致命灾变 (TankBuster/Magical/High) · 天星交错→mt", "[H1] Mortal Slayer (Magical TankBuster / High) - Celestial Intersection -> mt")
            .UseCommand("mit.ally.celestial_intersection", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd()
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_46230_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 致命灾变 (TankBuster/Magical/High) · 天星交错→st", "[H2] Mortal Slayer (Magical TankBuster / High) - Celestial Intersection -> st")
            .UseCommand("mit.ally.celestial_intersection", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd()
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_46232_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 致命灾变 (TankBuster/Magical/Lethal) · 擢升→mt", "[H1] Mortal Slayer (Magical TankBuster / Lethal) - Exaltation -> mt")
            .UseCommand("mit.ally.exaltation", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd()
            .Confirm("exaltation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_46232_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 致命灾变 (TankBuster/Magical/Lethal) · 擢升→st", "[H2] Mortal Slayer (Magical TankBuster / Lethal) - Exaltation -> st")
            .UseCommand("mit.ally.exaltation", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd()
            .Confirm("exaltation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_44489_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 喋血 (Raidwide/Magical/Lethal) · 中间学派（H1轴）", "[H1] Slaughtershed (Magical Raidwide / Lethal) - Neutral Sect (H1 rotation)")
            .UseCommand("mit.party.neutral_sect")
            .RetryUntilWindowEnd()
            .Confirm("neutral-sect", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_44489_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 喋血 (Raidwide/Magical/Lethal) · 中间学派（H2轴）", "[H2] Slaughtershed (Magical Raidwide / Lethal) - Neutral Sect (H2 rotation)")
            .UseCommand("mit.party.neutral_sect")
            .RetryUntilWindowEnd()
            .Confirm("neutral-sect", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_47559_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("追猎重击 (P2末尾击退) · 沉稳咏唱防击退", "P2 Raptor Knuckles (Physical Knockback / Medium) - Surecast (knockback immunity)")
            .UseCommand("util.anti_kb")
            .Confirm("surecast", timeoutMs: 4000, phaseBound: true);
    }
}
