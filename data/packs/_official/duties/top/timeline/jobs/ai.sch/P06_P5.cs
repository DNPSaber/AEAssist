using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Scholar;

public sealed class P06_P5Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey ExcogitationKey = new("excogitation");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 19301, 24605);

        plan.OnMechanic("p5_33196_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P5-D 太阳射线（Magical/TankBuster/Lethal） · 深谋远虑(mt)", "[H2] P5-D Solar Ray (Magical TankBuster / Lethal) - Excogitation [target=mt]")
            .Run(TryExcogitationMt);

        plan.OnMechanic("p5_33196_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P5-D 太阳射线（Magical/TankBuster/Lethal） · 深谋远虑(mt)", "[H1] P5-D Solar Ray (Magical TankBuster / Lethal) - Excogitation [target=mt]")
            .Run(TryExcogitationMt);

        plan.OnMechanic("p5_31489_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P5-D 太阳射线（Magical/TankBuster/Lethal） · 生命回生法(st)", "[H2] P5-D Solar Ray (Magical TankBuster / Lethal) - Protraction [target=st]")
            .UseCommand("mit.ally.protraction", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p5_31489_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P5-D 太阳射线（Magical/TankBuster/Lethal） · 生命回生法(st)", "[H1] P5-D Solar Ray (Magical TankBuster / Lethal) - Protraction [target=st]")
            .UseCommand("mit.ally.protraction", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p5_31624_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P5-D 代码：＊能＊（德尔塔）（Magical/Raidwide/Lethal） · 野战治疗阵", "[H2] P5-D Run: ****mi* (Delta Version) (Magical Raidwide / Lethal) - Sacred Soil")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p5_31624_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P5-D 代码：＊能＊（德尔塔）（Magical/Raidwide/Lethal） · 野战治疗阵", "[H1] P5-D Run: ****mi* (Delta Version) (Magical Raidwide / Lethal) - Sacred Soil")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p5_31624_1", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P5-D 代码：＊能＊（德尔塔）（Magical/Raidwide/Lethal） · 异想的幻光", "[H2] P5-D Run: ****mi* (Delta Version) (Magical Raidwide / Lethal) - Fey Illumination")
            .UseCommand("mit.party.fey_illumination")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p5_31624_1", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P5-D 代码：＊能＊（德尔塔）（Magical/Raidwide/Lethal） · 异想的幻光", "[H1] P5-D Run: ****mi* (Delta Version) (Magical Raidwide / Lethal) - Fey Illumination")
            .UseCommand("mit.party.fey_illumination")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p5_33196_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P5-D 太阳射线（Magical/TankBuster/Lethal） · 深谋远虑(st)", "[H2] P5-D Solar Ray (Magical TankBuster / Lethal) - Excogitation [target=st]")
            .Run(TryExcogitationSt);

        plan.OnMechanic("p5_33196_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P5-D 太阳射线（Magical/TankBuster/Lethal） · 深谋远虑(st)", "[H1] P5-D Solar Ray (Magical TankBuster / Lethal) - Excogitation [target=st]")
            .Run(TryExcogitationSt);

        plan.OnMechanic("p5_31489_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P5-D 太阳射线（Magical/TankBuster/Lethal） · 生命回生法(mt)", "[H2] P5-D Solar Ray (Magical TankBuster / Lethal) - Protraction [target=mt]")
            .UseCommand("mit.ally.protraction", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p5_31489_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P5-D 太阳射线（Magical/TankBuster/Lethal） · 生命回生法(mt)", "[H1] P5-D Solar Ray (Magical TankBuster / Lethal) - Protraction [target=mt]")
            .UseCommand("mit.ally.protraction", "target", TimelineValue.FromUtf8String("mt"))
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
