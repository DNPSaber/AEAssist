using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Tea.Sage;

public sealed class P07_P6Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey KrasisKey = new("krasis");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p6");

        plan.HoldBurstWindow("p6", 6670, 77913);
        plan.AllowBurstWindow("p6", 77913, 81785);
        plan.AllowBurstWindow("p6", 95967, 97913);
        plan.AllowBurstWindow("p6", 197913, 217913);
        plan.AllowBurstWindow("p6", 317913, 337913);

        plan.OnMechanic("p6_18573_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P6 群体断罪（Magical/MultiHit/Low）· 坚角清汁", "[H2] P6 Collective Reprobation (Magical MultiHit / Low) - Kerachole")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd()
            .Confirm("kerachole", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_18530_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P6 连带神判（Magical/Raidwide/High）· 坚角清汁", "[H1] P6 Plaint of Solidarity (Magical Raidwide / High) - Kerachole")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd()
            .Confirm("kerachole", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_18530_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P6 连带神判（Magical/Raidwide/High）· 坚角清汁", "[H2] P6 Plaint of Solidarity (Magical Raidwide / High) - Kerachole")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd()
            .Confirm("kerachole", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_18579_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P6 加重诛罚（Magical/TankBuster/High）· 自生(MT) · 就绪时自生(MT) · Lv86技能，Lv80同步不可用", "[H1] P6 Ordained Capital Punishment (Magical TankBuster / High) - Krasis [target=mt] - Krasis if ready (MT) - Lv86 skill, N/A synced Lv80")
            .Run(InvokeKrasisMtIfReady);

        plan.OnMechanic("p6_18579_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P6 加重诛罚（Magical/TankBuster/High）· 自生(ST) · 就绪时自生(ST) · Lv86技能，Lv80同步不可用", "[H2] P6 Ordained Capital Punishment (Magical TankBuster / High) - Krasis [target=st] - Krasis if ready (ST) - Lv86 skill, N/A synced Lv80")
            .Run(InvokeKrasisStIfReady);

        plan.OnMechanic("p6_18577_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P6 诛罚（Magical/TankBuster/Lethal）· 白牛清汁(MT)", "[H1] P6 Ordained Punishment (Magical TankBuster / Lethal) - Taurochole [target=mt]")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p6_18577_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P6 诛罚（Magical/TankBuster/Lethal）· 白牛清汁(ST)", "[H2] P6 Ordained Punishment (Magical TankBuster / Lethal) - Taurochole [target=st]")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p6_18530_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P6 连带神判（Magical/Raidwide/High）· 坚角清汁", "[H1] P6 Plaint of Solidarity (Magical Raidwide / High) - Kerachole")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd()
            .Confirm("kerachole", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_18530_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P6 连带神判（Magical/Raidwide/High）· 坚角清汁", "[H2] P6 Plaint of Solidarity (Magical Raidwide / High) - Kerachole")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd()
            .Confirm("kerachole", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_18579_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P6 加重诛罚（Magical/TankBuster/Lethal）· 自生(MT) · 就绪时自生(MT) · Lv86技能，Lv80同步不可用", "[H1] P6 Ordained Capital Punishment (Magical TankBuster / Lethal) - Krasis [target=mt] - Krasis if ready (MT) - Lv86 skill, N/A synced Lv80")
            .Run(InvokeKrasisMtIfReady);

        plan.OnMechanic("p6_18579_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P6 加重诛罚（Magical/TankBuster/Lethal）· 自生(ST) · 就绪时自生(ST) · Lv86技能，Lv80同步不可用", "[H2] P6 Ordained Capital Punishment (Magical TankBuster / Lethal) - Krasis [target=st] - Krasis if ready (ST) - Lv86 skill, N/A synced Lv80")
            .Run(InvokeKrasisStIfReady);

        plan.OnMechanic("p6_18580_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P6 株连（Magical/Raidwide/Lethal）· 坚角清汁", "[H1] P6 Irresistible Grace (Magical Raidwide / Lethal) - Kerachole")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd()
            .Confirm("kerachole", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_18580_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P6 株连（Magical/Raidwide/Lethal）· 泛输血", "[H1] P6 Irresistible Grace (Magical Raidwide / Lethal) - Panhaima")
            .UseCommand("mit.party.panhaima")
            .RetryUntilWindowEnd()
            .Confirm("panhaima", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_18580_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P6 株连（Magical/Raidwide/Lethal）· 整体论", "[H2] P6 Irresistible Grace (Magical Raidwide / Lethal) - Holos")
            .UseCommand("mit.party.holos")
            .RetryUntilWindowEnd()
            .Confirm("holos", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_18580_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P6 株连（Magical/Raidwide/Lethal）· 坚角清汁", "[H2] P6 Irresistible Grace (Magical Raidwide / Lethal) - Kerachole")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd()
            .Confirm("kerachole", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_18579_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P6 加重诛罚（Magical/TankBuster/Lethal）· 白牛清汁(MT)", "[H1] P6 Ordained Capital Punishment (Magical TankBuster / Lethal) - Taurochole [target=mt]")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p6_18579_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P6 加重诛罚（Magical/TankBuster/Lethal）· 白牛清汁(ST)", "[H2] P6 Ordained Capital Punishment (Magical TankBuster / Lethal) - Taurochole [target=st]")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p6_18580_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P6 株连（Magical/Raidwide/Lethal）· 整体论", "[H1] P6 Irresistible Grace (Magical Raidwide / Lethal) - Holos")
            .UseCommand("mit.party.holos")
            .RetryUntilWindowEnd()
            .Confirm("holos", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_18580_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P6 株连（Magical/Raidwide/Lethal）· 坚角清汁", "[H1] P6 Irresistible Grace (Magical Raidwide / Lethal) - Kerachole")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd()
            .Confirm("kerachole", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_18580_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P6 株连（Magical/Raidwide/Lethal）· 坚角清汁", "[H2] P6 Irresistible Grace (Magical Raidwide / Lethal) - Kerachole")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd()
            .Confirm("kerachole", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_18580_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P6 株连（Magical/Raidwide/Lethal）· 泛输血", "[H2] P6 Irresistible Grace (Magical Raidwide / Lethal) - Panhaima")
            .UseCommand("mit.party.panhaima")
            .RetryUntilWindowEnd()
            .Confirm("panhaima", timeoutMs: 4000, phaseBound: true);
    }

    private static void InvokeKrasisMtIfReady(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (FrameQuery.ActionReadyForExplicitTarget(in frame, KrasisKey))
            ctx.InvokeCommand("mit.ally.krasis", "target", TimelineValue.FromUtf8String("mt"));
    }

    private static void InvokeKrasisStIfReady(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (FrameQuery.ActionReadyForExplicitTarget(in frame, KrasisKey))
            ctx.InvokeCommand("mit.ally.krasis", "target", TimelineValue.FromUtf8String("st"));
    }
}
