using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Sage;

public sealed class P01_P1Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey KrasisKey = new("krasis");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1", "p1-end");

        plan.AllowBurstWindow("p1", 5000, 25000);
        plan.HoldBurstWindow("p1-end", 0, 3384);
        plan.AllowBurstWindow("p1-end", 3384, 4586);

        plan.OnMechanic("p1_31498_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P1 冲击波（Magical/TankBuster/Lethal） · 白牛清汁(mt)", "[H2] P1 Blaster (Magical TankBuster / Lethal) - Taurochole [target=mt]")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd()
            .Confirm("taurochole", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_31498_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P1 冲击波（Magical/TankBuster/Lethal） · 白牛清汁(mt)", "[H1] P1 Blaster (Magical TankBuster / Lethal) - Taurochole [target=mt]")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd()
            .Confirm("taurochole", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_31498_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P1 冲击波（Magical/TankBuster/Lethal） · 混合(st)", "[H2] P1 Blaster (Magical TankBuster / Lethal) - Krasis [target=st]")
            .Run(TryKrasisSt);

        plan.OnMechanic("p1_31498_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P1 冲击波（Magical/TankBuster/Lethal） · 混合(st)", "[H1] P1 Blaster (Magical TankBuster / Lethal) - Krasis [target=st]")
            .Run(TryKrasisSt);

        plan.OnMechanic("p1_31503_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P1 大功率波动炮P（Magical/Raidwide/High） · 坚角清汁", "[H2] P1 Condensed Wave Cannon Kyrios (Magical Raidwide / High) - Kerachole")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd()
            .Confirm("kerachole", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_31503_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P1 大功率波动炮P（Magical/Raidwide/High） · 坚角清汁", "[H1] P1 Condensed Wave Cannon Kyrios (Magical Raidwide / High) - Kerachole")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd()
            .Confirm("kerachole", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_31503_1", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P1 大功率波动炮P（Magical/Raidwide/High） · 整体论", "[H2] P1 Condensed Wave Cannon Kyrios (Magical Raidwide / High) - Holos")
            .UseCommand("mit.party.holos")
            .RetryUntilWindowEnd()
            .Confirm("holos", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_31503_1", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P1 大功率波动炮P（Magical/Raidwide/High） · 整体论", "[H1] P1 Condensed Wave Cannon Kyrios (Magical Raidwide / High) - Holos")
            .UseCommand("mit.party.holos")
            .RetryUntilWindowEnd()
            .Confirm("holos", timeoutMs: 4000, phaseBound: true);
    }

    private static void TryKrasisSt(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (FrameQuery.ActionReady(in frame, KrasisKey))
            ctx.InvokeCommand("mit.ally.krasis", "target", TimelineValue.FromUtf8String("st"));
    }
}
