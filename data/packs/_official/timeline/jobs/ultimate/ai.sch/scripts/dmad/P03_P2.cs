using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dmad.Scholar;

public sealed class P03_P2Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey ExcogitationKey = new("excogitation");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 46417, 61417);
        plan.AllowBurstWindow("p2", 166417, 168746);

        plan.OnMechanic("p2_49740_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P2 终末双腕（Physical/TankBuster/Lethal）· 生命回生法(MT) · 单减MT", "[H1] P2 Ultimate Embrace (Physical TankBuster / Lethal) - Protraction [target=mt] - spot mit MT")
            .UseCommand("mit.ally.protraction", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_49740_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P2 终末双腕（Physical/TankBuster/Lethal）· 生命回生法(ST) · 单减ST", "[H2] P2 Ultimate Embrace (Physical TankBuster / Lethal) - Protraction [target=st] - spot mit ST")
            .UseCommand("mit.ally.protraction", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_47804_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P2 遗弃末世（Magical/Raidwide/Lethal）· 异想的幻光", "[H1] P2 Forsaken (Magical Raidwide / Lethal) - Fey Illumination")
            .UseCommand("mit.party.fey_illumination")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_47804_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P2 遗弃末世（Magical/Raidwide/Lethal）· 野战治疗阵", "[H2] P2 Forsaken (Magical Raidwide / Lethal) - Sacred Soil")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_47809_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P2 咏唱危机·散碎（Magical/TankBuster/High）· 深谋远虑之策(MT) · 单减MT", "[H1] P2 Spellscatter (Magical TankBuster / High) - Excogitation [target=mt] - spot mit MT")
            .Run(TryExcogitationMt);

        plan.OnMechanic("p2_47809_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P2 咏唱危机·散碎（Magical/TankBuster/High）· 深谋远虑之策(ST) · 单减ST", "[H2] P2 Spellscatter (Magical TankBuster / High) - Excogitation [target=st] - spot mit ST")
            .Run(TryExcogitationSt);

        plan.OnMechanic("p2_47810_4", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P2 咏唱危机·波动（Magical/TankBuster/High）· 生命回生法(MT) · 单减MT", "[H1] P2 Spellwave (Magical TankBuster / High) - Protraction [target=mt] - spot mit MT")
            .UseCommand("mit.ally.protraction", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_47810_4", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P2 咏唱危机·波动（Magical/TankBuster/High）· 生命回生法(ST) · 单减ST", "[H2] P2 Spellwave (Magical TankBuster / High) - Protraction [target=st] - spot mit ST")
            .UseCommand("mit.ally.protraction", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_47810_7", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P2 咏唱危机·波动（Magical/TankBuster/High）· 深谋远虑之策(MT) · 单减MT", "[H1] P2 Spellwave (Magical TankBuster / High) - Excogitation [target=mt] - spot mit MT")
            .Run(TryExcogitationMt);

        plan.OnMechanic("p2_47810_7", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P2 咏唱危机·波动（Magical/TankBuster/High）· 深谋远虑之策(ST) · 单减ST", "[H2] P2 Spellwave (Magical TankBuster / High) - Excogitation [target=st] - spot mit ST")
            .Run(TryExcogitationSt);

        plan.OnMechanic("p2_47805_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P2 制裁之光（Magical/Raidwide/Lethal）· 野战治疗阵", "[H1] P2 Light of Judgment (Magical Raidwide / Lethal) - Sacred Soil")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_47805_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P2 制裁之光（Magical/Raidwide/Lethal）· 疾风怒涛之计", "[H2] P2 Light of Judgment (Magical Raidwide / Lethal) - Expedient")
            .UseCommand("mit.party.expedient")
            .RetryUntilWindowEnd()
            .Confirm("expedient", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_47823_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P2 破坏之翼（Magical/TankBuster/Lethal）· 深谋远虑之策(MT) · 单减MT", "[H1] P2 Wings of Destruction (Magical TankBuster / Lethal) - Excogitation [target=mt] - spot mit MT")
            .Run(TryExcogitationMt);

        plan.OnMechanic("p2_47823_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P2 破坏之翼（Magical/TankBuster/Lethal）· 深谋远虑之策(ST) · 单减ST", "[H2] P2 Wings of Destruction (Magical TankBuster / Lethal) - Excogitation [target=st] - spot mit ST")
            .Run(TryExcogitationSt);

        plan.OnMechanic("p2_49740_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P2 终末双腕（Physical/TankBuster/Lethal）· 生命回生法(MT) · 单减MT", "[H1] P2 Ultimate Embrace (Physical TankBuster / Lethal) - Protraction [target=mt] - spot mit MT")
            .UseCommand("mit.ally.protraction", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_49740_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P2 终末双腕（Physical/TankBuster/Lethal）· 生命回生法(ST) · 单减ST", "[H2] P2 Ultimate Embrace (Physical TankBuster / Lethal) - Protraction [target=st] - spot mit ST")
            .UseCommand("mit.ally.protraction", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();
    }

    private static void TryExcogitationMt(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (FrameQuery.ActionReady(in frame, ExcogitationKey))
            ctx.InvokeCommand("mit.ally.excogitation", "target", TimelineValue.FromUtf8String("mt"));
    }

    private static void TryExcogitationSt(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (FrameQuery.ActionReady(in frame, ExcogitationKey))
            ctx.InvokeCommand("mit.ally.excogitation", "target", TimelineValue.FromUtf8String("st"));
    }
}
