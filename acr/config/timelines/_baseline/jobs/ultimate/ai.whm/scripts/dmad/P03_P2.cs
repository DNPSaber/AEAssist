using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dmad.WhiteMage;

public sealed class P03_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 46417, 61417);
        plan.AllowBurstWindow("p2", 166417, 168746);

        plan.OnMechanic("p2_49740_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P2 终末双腕（Physical/TankBuster/Lethal）· 水流幕(MT) · 单减MT", "[H1] P2 Ultimate Embrace (Physical TankBuster / Lethal) - Aquaveil [target=mt] - spot mit MT")
            .UseCommand("mit.ally.aquaveil", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_49740_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P2 终末双腕（Physical/TankBuster/Lethal）· 水流幕(ST) · 单减ST", "[H2] P2 Ultimate Embrace (Physical TankBuster / Lethal) - Aquaveil [target=st] - spot mit ST")
            .UseCommand("mit.ally.aquaveil", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_47804_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P2 遗弃末世（Magical/Raidwide/Lethal）· 节制", "[H1] P2 Forsaken (Magical Raidwide / Lethal) - Temperance")
            .UseCommand("mit.party.temperance")
            .RetryUntilWindowEnd()
            .Confirm("temperance", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_47804_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P2 遗弃末世（Magical/Raidwide/Lethal）· 全大赦", "[H2] P2 Forsaken (Magical Raidwide / Lethal) - Plenary Indulgence")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd()
            .Confirm("plenary-indulgence", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_47809_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P2 咏唱危机·散碎（Magical/TankBuster/High）· 神祝祷(MT) · 单减MT", "[H1] P2 Spellscatter (Magical TankBuster / High) - Divine Benison [target=mt] - spot mit MT")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_47809_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P2 咏唱危机·散碎（Magical/TankBuster/High）· 神祝祷(ST) · 单减ST", "[H2] P2 Spellscatter (Magical TankBuster / High) - Divine Benison [target=st] - spot mit ST")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_47810_4", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P2 咏唱危机·波动（Magical/TankBuster/High）· 水流幕(MT) · 单减MT", "[H1] P2 Spellwave (Magical TankBuster / High) - Aquaveil [target=mt] - spot mit MT")
            .UseCommand("mit.ally.aquaveil", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_47810_4", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P2 咏唱危机·波动（Magical/TankBuster/High）· 水流幕(ST) · 单减ST", "[H2] P2 Spellwave (Magical TankBuster / High) - Aquaveil [target=st] - spot mit ST")
            .UseCommand("mit.ally.aquaveil", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_47810_7", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P2 咏唱危机·波动（Magical/TankBuster/High）· 神祝祷(MT) · 单减MT", "[H1] P2 Spellwave (Magical TankBuster / High) - Divine Benison [target=mt] - spot mit MT")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_47810_7", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P2 咏唱危机·波动（Magical/TankBuster/High）· 神祝祷(ST) · 单减ST", "[H2] P2 Spellwave (Magical TankBuster / High) - Divine Benison [target=st] - spot mit ST")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_47805_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P2 制裁之光（Magical/Raidwide/Lethal）· 全大赦", "[H1] P2 Light of Judgment (Magical Raidwide / Lethal) - Plenary Indulgence")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd()
            .Confirm("plenary-indulgence", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_47805_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P2 制裁之光（Magical/Raidwide/Lethal）· 节制", "[H2] P2 Light of Judgment (Magical Raidwide / Lethal) - Temperance")
            .UseCommand("mit.party.temperance")
            .RetryUntilWindowEnd()
            .Confirm("temperance", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_47823_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P2 破坏之翼（Magical/TankBuster/Lethal）· 神祝祷(MT) · 单减MT", "[H1] P2 Wings of Destruction (Magical TankBuster / Lethal) - Divine Benison [target=mt] - spot mit MT")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_47823_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P2 破坏之翼（Magical/TankBuster/Lethal）· 神祝祷(ST) · 单减ST", "[H2] P2 Wings of Destruction (Magical TankBuster / Lethal) - Divine Benison [target=st] - spot mit ST")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_49740_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P2 终末双腕（Physical/TankBuster/Lethal）· 水流幕(MT) · 单减MT", "[H1] P2 Ultimate Embrace (Physical TankBuster / Lethal) - Aquaveil [target=mt] - spot mit MT")
            .UseCommand("mit.ally.aquaveil", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_49740_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P2 终末双腕（Physical/TankBuster/Lethal）· 水流幕(ST) · 单减ST", "[H2] P2 Ultimate Embrace (Physical TankBuster / Lethal) - Aquaveil [target=st] - spot mit ST")
            .UseCommand("mit.ally.aquaveil", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();
    }
}
