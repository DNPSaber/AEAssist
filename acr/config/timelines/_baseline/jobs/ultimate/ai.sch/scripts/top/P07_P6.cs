using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Scholar;

public sealed class P07_P6Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey ExcogitationKey = new("excogitation");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p6");

        plan.AllowBurstWindow("p6", 160381, 175381);
        plan.HoldBurstWindow("p6", 241126, 245884);

        plan.OnMechanic("p6_32788_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P5-S/O 代码：＊能＊（西格玛）（Magical/Raidwide/Lethal） · 野战治疗阵", "[H2] P5-S/O Run: ****mi* (Sigma Version) (Magical Raidwide / Lethal) - Sacred Soil")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p6_32788_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P5-S/O 代码：＊能＊（西格玛）（Magical/Raidwide/Lethal） · 野战治疗阵", "[H1] P5-S/O Run: ****mi* (Sigma Version) (Magical Raidwide / Lethal) - Sacred Soil")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p6_33197_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P5-S/O 太阳射线（Magical/TankBuster/Lethal） · 深谋远虑(mt)", "[H2] P5-S/O Solar Ray (Magical TankBuster / Lethal) - Excogitation [target=mt]")
            .Run(TryExcogitationMt);

        plan.OnMechanic("p6_33197_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P5-S/O 太阳射线（Magical/TankBuster/Lethal） · 深谋远虑(mt)", "[H1] P5-S/O Solar Ray (Magical TankBuster / Lethal) - Excogitation [target=mt]")
            .Run(TryExcogitationMt);

        plan.OnMechanic("p6_32789_1", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P5-S/O 代码：＊能＊（欧米茄）（Magical/Raidwide/Lethal） · 疾风怒涛之计", "[H2] P5-S/O Run: ****mi* (Omega Version) (Magical Raidwide / Lethal) - Expedient")
            .UseCommand("mit.party.expedient")
            .RetryUntilWindowEnd()
            .Confirm("expedient", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_32789_1", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P5-S/O 代码：＊能＊（欧米茄）（Magical/Raidwide/Lethal） · 疾风怒涛之计", "[H1] P5-S/O Run: ****mi* (Omega Version) (Magical Raidwide / Lethal) - Expedient")
            .UseCommand("mit.party.expedient")
            .RetryUntilWindowEnd()
            .Confirm("expedient", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_33197_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P5-S/O 太阳射线（Magical/TankBuster/Lethal） · 深谋远虑(st)", "[H2] P5-S/O Solar Ray (Magical TankBuster / Lethal) - Excogitation [target=st]")
            .Run(TryExcogitationSt);

        plan.OnMechanic("p6_33197_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P5-S/O 太阳射线（Magical/TankBuster/Lethal） · 深谋远虑(st)", "[H1] P5-S/O Solar Ray (Magical TankBuster / Lethal) - Excogitation [target=st]")
            .Run(TryExcogitationSt);

        plan.OnMechanic("p6_32626_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P5-S/O 盲信（Magical/Raidwide/High） · 野战治疗阵", "[H2] P5-S/O Blind Faith (Magical Raidwide / High) - Sacred Soil")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p6_32626_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P5-S/O 盲信（Magical/Raidwide/High） · 野战治疗阵", "[H1] P5-S/O Blind Faith (Magical Raidwide / High) - Sacred Soil")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();

        plan.AtPhaseTime("p6", 33393, windowMs: 1500)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P5-S 能量放出 · 沉稳咏唱防击退", "[H1] P5 Sigma Discharger - Surecast anti-KB")
            .UseCommand("util.anti_kb");

        plan.AtPhaseTime("p6", 33393, windowMs: 1500)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P5-S 能量放出 · 沉稳咏唱防击退", "[H2] P5 Sigma Discharger - Surecast anti-KB")
            .UseCommand("util.anti_kb");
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
