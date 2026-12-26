using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dmad.Scholar;

public sealed class P01_P1Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey ExcogitationKey = new("excogitation");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.OnPhaseEnter("p1").ApplyMutation("mut.heal.off");

        plan.AllowBurstWindow("p1", 5000, 20000);
        plan.AllowBurstWindow("p1", 125000, 140000);

        plan.OnMechanic("p1_50179_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P1 恶狠狠毁荡（Magical/TankBuster/Lethal）· 生命回生法(MT) · 单减MT", "[H1] P1 Revolting Ruin III (Magical TankBuster / Lethal) - Protraction [target=mt] - spot mit MT")
            .UseCommand("mit.ally.protraction", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_50179_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P1 恶狠狠毁荡（Magical/TankBuster/Lethal）· 生命回生法(ST) · 单减ST", "[H2] P1 Revolting Ruin III (Magical TankBuster / Lethal) - Protraction [target=st] - spot mit ST")
            .UseCommand("mit.ally.protraction", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_50401_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P1 恶狠狠毁荡（Magical/TankBuster/Lethal）· 深谋远虑之策(MT) · 单减MT", "[H1] P1 Revolting Ruin III (Magical TankBuster / Lethal) - Excogitation [target=mt] - spot mit MT")
            .Run(TryExcogitationMt);

        plan.OnMechanic("p1_50401_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P1 恶狠狠毁荡（Magical/TankBuster/Lethal）· 深谋远虑之策(ST) · 单减ST", "[H2] P1 Revolting Ruin III (Magical TankBuster / Lethal) - Excogitation [target=st] - spot mit ST")
            .Run(TryExcogitationSt);

        plan.OnMechanic("p1_47786_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P1 爆炸（Magical/MultiHit/Lethal）· 异想的幻光", "[H1] P1 Explosion (Magical MultiHit / Lethal) - Fey Illumination")
            .UseCommand("mit.party.fey_illumination")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_47786_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P1 爆炸（Magical/MultiHit/Lethal）· 野战治疗阵", "[H2] P1 Explosion (Magical MultiHit / Lethal) - Sacred Soil")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_50722_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P1 制裁之光（Magical/Raidwide/Lethal）· 野战治疗阵", "[H1] P1 Light of Judgment (Magical Raidwide / Lethal) - Sacred Soil")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_50722_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P1 制裁之光（Magical/Raidwide/Lethal）· 疾风怒涛之计", "[H2] P1 Light of Judgment (Magical Raidwide / Lethal) - Expedient")
            .UseCommand("mit.party.expedient")
            .RetryUntilWindowEnd()
            .Confirm("expedient", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_49739_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P1 超驱动（Magical/TankBuster/Lethal）· 深谋远虑之策(MT) · 单减MT", "[H1] P1 Hyperdrive (Magical TankBuster / Lethal) - Excogitation [target=mt] - spot mit MT")
            .Run(TryExcogitationMt);

        plan.OnMechanic("p1_49739_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P1 超驱动（Magical/TankBuster/Lethal）· 深谋远虑之策(ST) · 单减ST", "[H2] P1 Hyperdrive (Magical TankBuster / Lethal) - Excogitation [target=st] - spot mit ST")
            .Run(TryExcogitationSt);

        plan.OnMechanic("p1_50179_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P1 恶狠狠毁荡（Magical/TankBuster/Lethal）· 生命回生法(MT) · 单减MT", "[H1] P1 Revolting Ruin III (Magical TankBuster / Lethal) - Protraction [target=mt] - spot mit MT")
            .UseCommand("mit.ally.protraction", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_50179_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P1 恶狠狠毁荡（Magical/TankBuster/Lethal）· 生命回生法(ST) · 单减ST", "[H2] P1 Revolting Ruin III (Magical TankBuster / Lethal) - Protraction [target=st] - spot mit ST")
            .UseCommand("mit.ally.protraction", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_50722_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P1 制裁之光（Magical/Raidwide/Lethal）· 野战治疗阵", "[H1] P1 Light of Judgment (Magical Raidwide / Lethal) - Sacred Soil")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_50722_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P1 制裁之光（Magical/Raidwide/Lethal）· 炽天召唤", "[H2] P1 Light of Judgment (Magical Raidwide / Lethal) - Summon Seraph")
            .UseCommand("mit.party.seraph")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_49739_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P1 超驱动（Magical/TankBuster/Lethal）· 深谋远虑之策(MT) · 单减MT", "[H1] P1 Hyperdrive (Magical TankBuster / Lethal) - Excogitation [target=mt] - spot mit MT")
            .Run(TryExcogitationMt);

        plan.OnMechanic("p1_49739_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P1 超驱动（Magical/TankBuster/Lethal）· 深谋远虑之策(ST) · 单减ST", "[H2] P1 Hyperdrive (Magical TankBuster / Lethal) - Excogitation [target=st] - spot mit ST")
            .Run(TryExcogitationSt);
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
