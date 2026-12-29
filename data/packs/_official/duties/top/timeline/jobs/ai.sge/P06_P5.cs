using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Sage;

public sealed class P06_P5Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey KrasisKey = new("krasis");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 19301, 24605);

        plan.OnMechanic("p5_33196_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P5-D 太阳射线（Magical/TankBuster/Lethal） · 白牛清汁(mt)", "[H2] P5-D Solar Ray (Magical TankBuster / Lethal) - Taurochole [target=mt]")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd()
            .Confirm("taurochole", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_33196_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P5-D 太阳射线（Magical/TankBuster/Lethal） · 白牛清汁(mt)", "[H1] P5-D Solar Ray (Magical TankBuster / Lethal) - Taurochole [target=mt]")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd()
            .Confirm("taurochole", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_31489_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P5-D 太阳射线（Magical/TankBuster/Lethal） · 混合(st)", "[H2] P5-D Solar Ray (Magical TankBuster / Lethal) - Krasis [target=st]")
            .Run(TryKrasisSt);

        plan.OnMechanic("p5_31489_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P5-D 太阳射线（Magical/TankBuster/Lethal） · 混合(st)", "[H1] P5-D Solar Ray (Magical TankBuster / Lethal) - Krasis [target=st]")
            .Run(TryKrasisSt);

        plan.OnMechanic("p5_31624_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P5-D 代码：＊能＊（德尔塔）（Magical/Raidwide/Lethal） · 坚角清汁", "[H2] P5-D Run: ****mi* (Delta Version) (Magical Raidwide / Lethal) - Kerachole")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd()
            .Confirm("kerachole", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_31624_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P5-D 代码：＊能＊（德尔塔）（Magical/Raidwide/Lethal） · 坚角清汁", "[H1] P5-D Run: ****mi* (Delta Version) (Magical Raidwide / Lethal) - Kerachole")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd()
            .Confirm("kerachole", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_33196_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P5-D 太阳射线（Magical/TankBuster/Lethal） · 白牛清汁(st)", "[H2] P5-D Solar Ray (Magical TankBuster / Lethal) - Taurochole [target=st]")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd()
            .Confirm("taurochole", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_33196_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P5-D 太阳射线（Magical/TankBuster/Lethal） · 白牛清汁(st)", "[H1] P5-D Solar Ray (Magical TankBuster / Lethal) - Taurochole [target=st]")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd()
            .Confirm("taurochole", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_31489_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P5-D 太阳射线（Magical/TankBuster/Lethal） · 混合(mt)", "[H2] P5-D Solar Ray (Magical TankBuster / Lethal) - Krasis [target=mt]")
            .Run(TryKrasisMt);

        plan.OnMechanic("p5_31489_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P5-D 太阳射线（Magical/TankBuster/Lethal） · 混合(mt)", "[H1] P5-D Solar Ray (Magical TankBuster / Lethal) - Krasis [target=mt]")
            .Run(TryKrasisMt);
    }

    private static void TryKrasisMt(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (FrameQuery.ActionReady(in frame, KrasisKey))
            ctx.InvokeCommand("mit.ally.krasis", "target", TimelineValue.FromUtf8String("mt"));
    }

    private static void TryKrasisSt(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (FrameQuery.ActionReady(in frame, KrasisKey))
            ctx.InvokeCommand("mit.ally.krasis", "target", TimelineValue.FromUtf8String("st"));
    }
}
