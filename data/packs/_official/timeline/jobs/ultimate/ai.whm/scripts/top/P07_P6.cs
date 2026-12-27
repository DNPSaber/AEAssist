using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.WhiteMage;

public sealed class P07_P6Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p6");

        plan.AllowBurstWindow("p6", 160381, 175381);
        plan.HoldBurstWindow("p6", 241126, 245884);

        plan.OnMechanic("p6_32788_1", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P5-S/O 代码：＊能＊（西格玛）（Magical/Raidwide/Lethal） · 节制", "[H1] P5-S/O Run: ****mi* (Sigma Version) (Magical Raidwide / Lethal) - Temperance")
            .UseCommand("mit.party.temperance")
            .RetryUntilWindowEnd()
            .Confirm("temperance", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_32788_1", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P5-S/O 代码：＊能＊（西格玛）（Magical/Raidwide/Lethal） · 节制", "[H2] P5-S/O Run: ****mi* (Sigma Version) (Magical Raidwide / Lethal) - Temperance")
            .UseCommand("mit.party.temperance")
            .RetryUntilWindowEnd()
            .Confirm("temperance", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_32788_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P5-S/O 代码：＊能＊（西格玛）（Magical/Raidwide/Lethal） · 全大赦", "[H1] P5-S/O Run: ****mi* (Sigma Version) (Magical Raidwide / Lethal) - Plenary Indulgence")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd()
            .Confirm("plenary-indulgence", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_32788_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P5-S/O 代码：＊能＊（西格玛）（Magical/Raidwide/Lethal） · 全大赦", "[H2] P5-S/O Run: ****mi* (Sigma Version) (Magical Raidwide / Lethal) - Plenary Indulgence")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd()
            .Confirm("plenary-indulgence", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_33197_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P5-S/O 太阳射线（Magical/TankBuster/Lethal） · 水流幕(mt)", "[H1] P5-S/O Solar Ray (Magical TankBuster / Lethal) - Aquaveil [target=mt]")
            .UseCommand("mit.ally.aquaveil", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd()
            .Confirm("aquaveil", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_33197_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P5-S/O 太阳射线（Magical/TankBuster/Lethal） · 水流幕(mt)", "[H2] P5-S/O Solar Ray (Magical TankBuster / Lethal) - Aquaveil [target=mt]")
            .UseCommand("mit.ally.aquaveil", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd()
            .Confirm("aquaveil", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_31490_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P5-S/O 太阳射线（Magical/TankBuster/Lethal） · 神祝祷(st)", "[H1] P5-S/O Solar Ray (Magical TankBuster / Lethal) - Divine Benison [target=st]")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd()
            .Confirm("divine-benison", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_31490_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P5-S/O 太阳射线（Magical/TankBuster/Lethal） · 神祝祷(st)", "[H2] P5-S/O Solar Ray (Magical TankBuster / Lethal) - Divine Benison [target=st]")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd()
            .Confirm("divine-benison", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_33197_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P5-S/O 太阳射线（Magical/TankBuster/Lethal） · 水流幕(st)", "[H1] P5-S/O Solar Ray (Magical TankBuster / Lethal) - Aquaveil [target=st]")
            .UseCommand("mit.ally.aquaveil", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd()
            .Confirm("aquaveil", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_33197_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P5-S/O 太阳射线（Magical/TankBuster/Lethal） · 水流幕(st)", "[H2] P5-S/O Solar Ray (Magical TankBuster / Lethal) - Aquaveil [target=st]")
            .UseCommand("mit.ally.aquaveil", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd()
            .Confirm("aquaveil", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_31490_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P5-S/O 太阳射线（Magical/TankBuster/Lethal） · 神祝祷(mt)", "[H1] P5-S/O Solar Ray (Magical TankBuster / Lethal) - Divine Benison [target=mt]")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd()
            .Confirm("divine-benison", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_31490_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P5-S/O 太阳射线（Magical/TankBuster/Lethal） · 神祝祷(mt)", "[H2] P5-S/O Solar Ray (Magical TankBuster / Lethal) - Divine Benison [target=mt]")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd()
            .Confirm("divine-benison", timeoutMs: 4000, phaseBound: true);

        plan.AtPhaseTime("p6", 33393, windowMs: 1500)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P5-S 能量放出 · 沉稳咏唱防击退", "[H1] P5 Sigma Discharger - Surecast anti-KB")
            .UseCommand("util.anti_kb");

        plan.AtPhaseTime("p6", 33393, windowMs: 1500)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P5-S 能量放出 · 沉稳咏唱防击退", "[H2] P5 Sigma Discharger - Surecast anti-KB")
            .UseCommand("util.anti_kb");
    }
}
