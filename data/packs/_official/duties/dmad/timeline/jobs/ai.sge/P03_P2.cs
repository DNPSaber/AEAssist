using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dmad.Sage;

public sealed class P03_P2Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey KrasisKey = new("krasis");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 46417, 66417);
        plan.AllowBurstWindow("p2", 166417, 168746);

        plan.OnMechanic("p2_49740_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P2 终末双腕（Physical/TankBuster/Lethal）· 自生(MT) · 单减MT", "[H1] P2 Ultimate Embrace (Physical TankBuster / Lethal) - Krasis [target=mt] - spot mit MT")
            .Run(InvokeKrasisMtIfReady);

        plan.OnMechanic("p2_49740_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P2 终末双腕（Physical/TankBuster/Lethal）· 自生(ST) · 单减ST", "[H2] P2 Ultimate Embrace (Physical TankBuster / Lethal) - Krasis [target=st] - spot mit ST")
            .Run(InvokeKrasisStIfReady);

        plan.OnMechanic("p2_47804_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P2 遗弃末世（Magical/Raidwide/Lethal）· 整体论", "[H1] P2 Forsaken (Magical Raidwide / Lethal) - Holos")
            .UseCommand("mit.party.holos")
            .RetryUntilWindowEnd()
            .Confirm("holos", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_47804_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P2 遗弃末世（Magical/Raidwide/Lethal）· 坚角清汁", "[H2] P2 Forsaken (Magical Raidwide / Lethal) - Kerachole")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd()
            .Confirm("kerachole", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_47809_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P2 咏唱危机·散碎（Magical/TankBuster/High）· 白牛清汁(MT) · 单减MT", "[H1] P2 Spellscatter (Magical TankBuster / High) - Taurochole [target=mt] - spot mit MT")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_47809_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P2 咏唱危机·散碎（Magical/TankBuster/High）· 白牛清汁(ST) · 单减ST", "[H2] P2 Spellscatter (Magical TankBuster / High) - Taurochole [target=st] - spot mit ST")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_47810_4", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P2 咏唱危机·波动（Magical/TankBuster/High）· 自生(MT) · 单减MT", "[H1] P2 Spellwave (Magical TankBuster / High) - Krasis [target=mt] - spot mit MT")
            .Run(InvokeKrasisMtIfReady);

        plan.OnMechanic("p2_47810_4", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P2 咏唱危机·波动（Magical/TankBuster/High）· 自生(ST) · 单减ST", "[H2] P2 Spellwave (Magical TankBuster / High) - Krasis [target=st] - spot mit ST")
            .Run(InvokeKrasisStIfReady);

        plan.OnMechanic("p2_47810_7", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P2 咏唱危机·波动（Magical/TankBuster/High）· 白牛清汁(MT) · 单减MT", "[H1] P2 Spellwave (Magical TankBuster / High) - Taurochole [target=mt] - spot mit MT")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_47810_7", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P2 咏唱危机·波动（Magical/TankBuster/High）· 白牛清汁(ST) · 单减ST", "[H2] P2 Spellwave (Magical TankBuster / High) - Taurochole [target=st] - spot mit ST")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_47805_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P2 制裁之光（Magical/Raidwide/Lethal）· 坚角清汁", "[H1] P2 Light of Judgment (Magical Raidwide / Lethal) - Kerachole")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd()
            .Confirm("kerachole", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_47805_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P2 制裁之光（Magical/Raidwide/Lethal）· 泛输血", "[H2] P2 Light of Judgment (Magical Raidwide / Lethal) - Panhaima")
            .UseCommand("mit.party.panhaima")
            .RetryUntilWindowEnd()
            .Confirm("panhaima", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_47823_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P2 破坏之翼（Magical/TankBuster/Lethal）· 白牛清汁(MT) · 单减MT", "[H1] P2 Wings of Destruction (Magical TankBuster / Lethal) - Taurochole [target=mt] - spot mit MT")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_47823_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P2 破坏之翼（Magical/TankBuster/Lethal）· 白牛清汁(ST) · 单减ST", "[H2] P2 Wings of Destruction (Magical TankBuster / Lethal) - Taurochole [target=st] - spot mit ST")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_49740_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P2 终末双腕（Physical/TankBuster/Lethal）· 自生(MT) · 单减MT", "[H1] P2 Ultimate Embrace (Physical TankBuster / Lethal) - Krasis [target=mt] - spot mit MT")
            .Run(InvokeKrasisMtIfReady);

        plan.OnMechanic("p2_49740_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P2 终末双腕（Physical/TankBuster/Lethal）· 自生(ST) · 单减ST", "[H2] P2 Ultimate Embrace (Physical TankBuster / Lethal) - Krasis [target=st] - spot mit ST")
            .Run(InvokeKrasisStIfReady);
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
