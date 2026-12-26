using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.WhiteMage;

public sealed class P06_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 19301, 24605);

        plan.OnMechanic("p5_33196_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P5-D 太阳射线（Magical/TankBuster/Lethal） · 水流幕(mt)", "[H1] P5-D Solar Ray (Magical TankBuster / Lethal) - Aquaveil [target=mt]")
            .UseCommand("mit.ally.aquaveil", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd()
            .Confirm("aquaveil", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_33196_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P5-D 太阳射线（Magical/TankBuster/Lethal） · 水流幕(mt)", "[H2] P5-D Solar Ray (Magical TankBuster / Lethal) - Aquaveil [target=mt]")
            .UseCommand("mit.ally.aquaveil", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd()
            .Confirm("aquaveil", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_31489_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P5-D 太阳射线（Magical/TankBuster/Lethal） · 神祝祷(st)", "[H1] P5-D Solar Ray (Magical TankBuster / Lethal) - Divine Benison [target=st]")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd()
            .Confirm("divine-benison", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_31489_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P5-D 太阳射线（Magical/TankBuster/Lethal） · 神祝祷(st)", "[H2] P5-D Solar Ray (Magical TankBuster / Lethal) - Divine Benison [target=st]")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd()
            .Confirm("divine-benison", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_33196_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P5-D 太阳射线（Magical/TankBuster/Lethal） · 水流幕(st)", "[H1] P5-D Solar Ray (Magical TankBuster / Lethal) - Aquaveil [target=st]")
            .UseCommand("mit.ally.aquaveil", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd()
            .Confirm("aquaveil", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_33196_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P5-D 太阳射线（Magical/TankBuster/Lethal） · 水流幕(st)", "[H2] P5-D Solar Ray (Magical TankBuster / Lethal) - Aquaveil [target=st]")
            .UseCommand("mit.ally.aquaveil", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd()
            .Confirm("aquaveil", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_31489_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P5-D 太阳射线（Magical/TankBuster/Lethal） · 神祝祷(mt)", "[H1] P5-D Solar Ray (Magical TankBuster / Lethal) - Divine Benison [target=mt]")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd()
            .Confirm("divine-benison", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_31489_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P5-D 太阳射线（Magical/TankBuster/Lethal） · 神祝祷(mt)", "[H2] P5-D Solar Ray (Magical TankBuster / Lethal) - Divine Benison [target=mt]")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd()
            .Confirm("divine-benison", timeoutMs: 4000, phaseBound: true);
    }
}
