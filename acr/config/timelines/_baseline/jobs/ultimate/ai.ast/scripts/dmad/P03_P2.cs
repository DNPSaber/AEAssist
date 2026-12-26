using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dmad.Astrologian;

public sealed class P03_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 45917, 65917);
        plan.AllowBurstWindow("p2", 165917, 168746);

        plan.OnMechanic("p2_49740_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P2 终末双腕（Physical/TankBuster/Lethal）· 擢升(MT) · 单减MT", "[H1] P2 Ultimate Embrace (Physical TankBuster / Lethal) - Exaltation [target=mt] - spot mit MT")
            .UseCommand("mit.ally.exaltation", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_49740_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P2 终末双腕（Physical/TankBuster/Lethal）· 擢升(ST) · 单减ST", "[H2] P2 Ultimate Embrace (Physical TankBuster / Lethal) - Exaltation [target=st] - spot mit ST")
            .UseCommand("mit.ally.exaltation", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_47804_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P2 遗弃末世（Magical/Raidwide/Lethal）· 中间学派", "[H1] P2 Forsaken (Magical Raidwide / Lethal) - Neutral Sect")
            .UseCommand("mit.party.neutral_sect")
            .RetryUntilWindowEnd()
            .Confirm("neutral-sect", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_47804_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P2 遗弃末世（Magical/Raidwide/Lethal）· 命运之轮", "[H2] P2 Forsaken (Magical Raidwide / Lethal) - Collective Unconscious")
            .UseCommand("mit.party.collective_unconscious")
            .RetryUntilWindowEnd()
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_47809_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P2 咏唱危机·散碎（Magical/TankBuster/High）· 天星交错(MT) · 单减MT", "[H1] P2 Spellscatter (Magical TankBuster / High) - Celestial Intersection [target=mt] - spot mit MT")
            .UseCommand("mit.ally.celestial_intersection", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_47809_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P2 咏唱危机·散碎（Magical/TankBuster/High）· 天星交错(ST) · 单减ST", "[H2] P2 Spellscatter (Magical TankBuster / High) - Celestial Intersection [target=st] - spot mit ST")
            .UseCommand("mit.ally.celestial_intersection", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_47810_4", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P2 咏唱危机·波动（Magical/TankBuster/High）· 擢升(MT) · 单减MT", "[H1] P2 Spellwave (Magical TankBuster / High) - Exaltation [target=mt] - spot mit MT")
            .UseCommand("mit.ally.exaltation", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_47810_4", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P2 咏唱危机·波动（Magical/TankBuster/High）· 擢升(ST) · 单减ST", "[H2] P2 Spellwave (Magical TankBuster / High) - Exaltation [target=st] - spot mit ST")
            .UseCommand("mit.ally.exaltation", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_47810_7", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P2 咏唱危机·波动（Magical/TankBuster/High）· 天星交错(MT) · 单减MT", "[H1] P2 Spellwave (Magical TankBuster / High) - Celestial Intersection [target=mt] - spot mit MT")
            .UseCommand("mit.ally.celestial_intersection", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_47810_7", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P2 咏唱危机·波动（Magical/TankBuster/High）· 天星交错(ST) · 单减ST", "[H2] P2 Spellwave (Magical TankBuster / High) - Celestial Intersection [target=st] - spot mit ST")
            .UseCommand("mit.ally.celestial_intersection", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_47805_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P2 制裁之光（Magical/Raidwide/Lethal）· 命运之轮", "[H1] P2 Light of Judgment (Magical Raidwide / Lethal) - Collective Unconscious")
            .UseCommand("mit.party.collective_unconscious")
            .RetryUntilWindowEnd()
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_47805_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P2 制裁之光（Magical/Raidwide/Lethal）· 中间学派", "[H2] P2 Light of Judgment (Magical Raidwide / Lethal) - Neutral Sect")
            .UseCommand("mit.party.neutral_sect")
            .RetryUntilWindowEnd()
            .Confirm("neutral-sect", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_47823_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P2 破坏之翼（Magical/TankBuster/Lethal）· 天星交错(MT) · 单减MT", "[H1] P2 Wings of Destruction (Magical TankBuster / Lethal) - Celestial Intersection [target=mt] - spot mit MT")
            .UseCommand("mit.ally.celestial_intersection", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_47823_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P2 破坏之翼（Magical/TankBuster/Lethal）· 天星交错(ST) · 单减ST", "[H2] P2 Wings of Destruction (Magical TankBuster / Lethal) - Celestial Intersection [target=st] - spot mit ST")
            .UseCommand("mit.ally.celestial_intersection", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_49740_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P2 终末双腕（Physical/TankBuster/Lethal）· 擢升(MT) · 单减MT", "[H1] P2 Ultimate Embrace (Physical TankBuster / Lethal) - Exaltation [target=mt] - spot mit MT")
            .UseCommand("mit.ally.exaltation", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_49740_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P2 终末双腕（Physical/TankBuster/Lethal）· 擢升(ST) · 单减ST", "[H2] P2 Ultimate Embrace (Physical TankBuster / Lethal) - Exaltation [target=st] - spot mit ST")
            .UseCommand("mit.ally.exaltation", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();
    }
}
