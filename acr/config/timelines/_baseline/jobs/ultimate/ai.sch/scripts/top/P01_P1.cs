using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Scholar;

public sealed class P01_P1Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey ExcogitationKey = new("excogitation");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1", "p1-end");

        plan.OnPhaseEnter("p1").ApplyMutation("mut.heal.off");

        plan.AllowBurstWindow("p1", 5000, 20000);
        plan.HoldBurstWindow("p1-end", 0, 3384);
        plan.AllowBurstWindow("p1-end", 3384, 4586);

        plan.OnMechanic("p1_31498_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P1 冲击波（Magical/TankBuster/Lethal） · 深谋远虑(mt)", "[H2] P1 Blaster (Magical TankBuster / Lethal) - Excogitation [target=mt]")
            .Run(TryExcogitationMt);

        plan.OnMechanic("p1_31498_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P1 冲击波（Magical/TankBuster/Lethal） · 深谋远虑(mt)", "[H1] P1 Blaster (Magical TankBuster / Lethal) - Excogitation [target=mt]")
            .Run(TryExcogitationMt);

        plan.OnMechanic("p1_31498_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P1 冲击波（Magical/TankBuster/Lethal） · 生命回生法(st)", "[H2] P1 Blaster (Magical TankBuster / Lethal) - Protraction [target=st]")
            .UseCommand("mit.ally.protraction", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_31498_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P1 冲击波（Magical/TankBuster/Lethal） · 生命回生法(st)", "[H1] P1 Blaster (Magical TankBuster / Lethal) - Protraction [target=st]")
            .UseCommand("mit.ally.protraction", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_31503_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P1 大功率波动炮P（Magical/Raidwide/High） · 野战治疗阵", "[H2] P1 Condensed Wave Cannon Kyrios (Magical Raidwide / High) - Sacred Soil")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_31503_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P1 大功率波动炮P（Magical/Raidwide/High） · 野战治疗阵", "[H1] P1 Condensed Wave Cannon Kyrios (Magical Raidwide / High) - Sacred Soil")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_31503_1", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P1 大功率波动炮P（Magical/Raidwide/High） · 疾风怒涛之计", "[H2] P1 Condensed Wave Cannon Kyrios (Magical Raidwide / High) - Expedient")
            .UseCommand("mit.party.expedient")
            .RetryUntilWindowEnd()
            .Confirm("expedient", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_31503_1", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P1 大功率波动炮P（Magical/Raidwide/High） · 疾风怒涛之计", "[H1] P1 Condensed Wave Cannon Kyrios (Magical Raidwide / High) - Expedient")
            .UseCommand("mit.party.expedient")
            .RetryUntilWindowEnd()
            .Confirm("expedient", timeoutMs: 4000, phaseBound: true);
    }

    private static void TryExcogitationMt(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (FrameQuery.ActionReady(in frame, ExcogitationKey))
            ctx.InvokeCommand("mit.ally.excogitation", "target", TimelineValue.FromUtf8String("mt"));
    }
}
