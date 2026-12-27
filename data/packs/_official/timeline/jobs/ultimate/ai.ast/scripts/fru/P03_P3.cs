using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Fru.Astrologian;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3", "p3-end");

        plan.AllowBurstWindow("p3", 53172, 73172);

        plan.OnMechanic("p3_40266_1", TimelineAnchor.Impact, leadMs: 5000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P3 时间压缩·绝（Magical/Raidwide/Lethal）· 中间学派", "[H2] P3 Ultimate Relativity (Magical Raidwide / Lethal) - Neutral Sect")
            .UseCommand("mit.party.neutral_sect")
            .RetryUntilWindowEnd()
            .Confirm("neutral-sect", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_40266_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P3 时间压缩·绝（Magical/Raidwide/Lethal）· 命运之轮", "[H2] P3 Ultimate Relativity (Magical Raidwide / Lethal) - Collective Unconscious")
            .UseCommand("mit.party.collective_unconscious")
            .RetryUntilWindowEnd()
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_40282_1", TimelineAnchor.Impact, leadMs: 5000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P3 脉冲星震波（Magical/Raidwide/Lethal）· 中间学派", "[H1] P3 Shockwave Pulsar (Magical Raidwide / Lethal) - Neutral Sect")
            .UseCommand("mit.party.neutral_sect")
            .RetryUntilWindowEnd()
            .Confirm("neutral-sect", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_40282_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P3 脉冲星震波（Magical/Raidwide/Lethal）· 命运之轮", "[H1] P3 Shockwave Pulsar (Magical Raidwide / Lethal) - Collective Unconscious")
            .UseCommand("mit.party.collective_unconscious")
            .RetryUntilWindowEnd()
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_40290_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P3 黑色光环（Physical/TankBuster/Lethal）· 天星交错(MT)", "[H1] P3 Black Halo (Physical TankBuster / Lethal) - Celestial Intersection [target=mt]")
            .UseCommand("mit.ally.celestial_intersection", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3_40290_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P3 黑色光环（Physical/TankBuster/Lethal）· 擢升(MT)", "[H1] P3 Black Halo (Physical TankBuster / Lethal) - Exaltation [target=mt]")
            .UseCommand("mit.ally.exaltation", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3_40290_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P3 黑色光环（Physical/TankBuster/Lethal）· 天星交错(ST)", "[H2] P3 Black Halo (Physical TankBuster / Lethal) - Celestial Intersection [target=st]")
            .UseCommand("mit.ally.celestial_intersection", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3_40290_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P3 黑色光环（Physical/TankBuster/Lethal）· 擢升(ST)", "[H2] P3 Black Halo (Physical TankBuster / Lethal) - Exaltation [target=st]")
            .UseCommand("mit.ally.exaltation", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3_40282_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P3 脉冲星震波（Magical/Raidwide/Lethal）· 命运之轮", "[H1] P3 Shockwave Pulsar (Magical Raidwide / Lethal) - Collective Unconscious")
            .UseCommand("mit.party.collective_unconscious")
            .RetryUntilWindowEnd()
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);
    }
}
