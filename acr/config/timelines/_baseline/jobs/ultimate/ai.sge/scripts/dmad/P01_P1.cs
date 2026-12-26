using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dmad.Sage;

public sealed class P01_P1Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey KrasisKey = new("krasis");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 25000);
        plan.AllowBurstWindow("p1", 125000, 145000);

        plan.OnMechanic("p1_50179_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P1 恶狠狠毁荡（Magical/TankBuster/Lethal）· 自生(MT) · 单减MT", "[H1] P1 Revolting Ruin III (Magical TankBuster / Lethal) - Krasis [target=mt] - spot mit MT")
            .Run(InvokeKrasisMtIfReady);

        plan.OnMechanic("p1_50179_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P1 恶狠狠毁荡（Magical/TankBuster/Lethal）· 自生(ST) · 单减ST", "[H2] P1 Revolting Ruin III (Magical TankBuster / Lethal) - Krasis [target=st] - spot mit ST")
            .Run(InvokeKrasisStIfReady);

        plan.OnMechanic("p1_50401_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P1 恶狠狠毁荡（Magical/TankBuster/Lethal）· 白牛清汁(MT) · 单减MT", "[H1] P1 Revolting Ruin III (Magical TankBuster / Lethal) - Taurochole [target=mt] - spot mit MT")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_50401_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P1 恶狠狠毁荡（Magical/TankBuster/Lethal）· 白牛清汁(ST) · 单减ST", "[H2] P1 Revolting Ruin III (Magical TankBuster / Lethal) - Taurochole [target=st] - spot mit ST")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_47786_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P1 爆炸（Magical/MultiHit/Lethal）· 整体论", "[H1] P1 Explosion (Magical MultiHit / Lethal) - Holos")
            .UseCommand("mit.party.holos")
            .RetryUntilWindowEnd()
            .Confirm("holos", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_47786_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P1 爆炸（Magical/MultiHit/Lethal）· 坚角清汁", "[H2] P1 Explosion (Magical MultiHit / Lethal) - Kerachole")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd()
            .Confirm("kerachole", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_50722_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P1 制裁之光（Magical/Raidwide/Lethal）· 坚角清汁", "[H1] P1 Light of Judgment (Magical Raidwide / Lethal) - Kerachole")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd()
            .Confirm("kerachole", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_50722_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P1 制裁之光（Magical/Raidwide/Lethal）· 泛输血", "[H2] P1 Light of Judgment (Magical Raidwide / Lethal) - Panhaima")
            .UseCommand("mit.party.panhaima")
            .RetryUntilWindowEnd()
            .Confirm("panhaima", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_49739_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P1 超驱动（Magical/TankBuster/Lethal）· 白牛清汁(MT) · 单减MT", "[H1] P1 Hyperdrive (Magical TankBuster / Lethal) - Taurochole [target=mt] - spot mit MT")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_49739_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P1 超驱动（Magical/TankBuster/Lethal）· 白牛清汁(ST) · 单减ST", "[H2] P1 Hyperdrive (Magical TankBuster / Lethal) - Taurochole [target=st] - spot mit ST")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_50179_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P1 恶狠狠毁荡（Magical/TankBuster/Lethal）· 自生(MT) · 单减MT", "[H1] P1 Revolting Ruin III (Magical TankBuster / Lethal) - Krasis [target=mt] - spot mit MT")
            .Run(InvokeKrasisMtIfReady);

        plan.OnMechanic("p1_50179_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P1 恶狠狠毁荡（Magical/TankBuster/Lethal）· 自生(ST) · 单减ST", "[H2] P1 Revolting Ruin III (Magical TankBuster / Lethal) - Krasis [target=st] - spot mit ST")
            .Run(InvokeKrasisStIfReady);

        plan.OnMechanic("p1_50722_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P1 制裁之光（Magical/Raidwide/Lethal）· 坚角清汁", "[H1] P1 Light of Judgment (Magical Raidwide / Lethal) - Kerachole")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd()
            .Confirm("kerachole", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_50722_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P1 制裁之光（Magical/Raidwide/Lethal）· 智慧之爱", "[H2] P1 Light of Judgment (Magical Raidwide / Lethal) - Philosophia")
            .UseCommand("mit.party.philosophia")
            .RetryUntilWindowEnd()
            .Confirm("philosophia", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_49739_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P1 超驱动（Magical/TankBuster/Lethal）· 白牛清汁(MT) · 单减MT", "[H1] P1 Hyperdrive (Magical TankBuster / Lethal) - Taurochole [target=mt] - spot mit MT")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_49739_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P1 超驱动（Magical/TankBuster/Lethal）· 白牛清汁(ST) · 单减ST", "[H2] P1 Hyperdrive (Magical TankBuster / Lethal) - Taurochole [target=st] - spot mit ST")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();
    }

    private static void InvokeKrasisMtIfReady(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (FrameQuery.ActionReady(in frame, KrasisKey))
            ctx.InvokeCommand("mit.ally.krasis", "target", TimelineValue.FromUtf8String("mt"));
    }

    private static void InvokeKrasisStIfReady(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (FrameQuery.ActionReady(in frame, KrasisKey))
            ctx.InvokeCommand("mit.ally.krasis", "target", TimelineValue.FromUtf8String("st"));
    }
}
