using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Fru.WhiteMage;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3", "p3-end");

        plan.AllowBurstWindow("p3", 53172, 68172);

        plan.OnMechanic("p3_40266_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P3 时间压缩·绝（Magical/Raidwide/Lethal）· 节制", "[H2] P3 Ultimate Relativity (Magical Raidwide / Lethal) - Temperance")
            .UseCommand("mit.party.temperance")
            .RetryUntilWindowEnd()
            .Confirm("temperance", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_40266_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P3 时间压缩·绝（Magical/Raidwide/Lethal）· 全大赦", "[H2] P3 Ultimate Relativity (Magical Raidwide / Lethal) - Plenary Indulgence")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd()
            .Confirm("plenary-indulgence", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_40282_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P3 脉冲星震波（Magical/Raidwide/Lethal）· 节制", "[H1] P3 Shockwave Pulsar (Magical Raidwide / Lethal) - Temperance")
            .UseCommand("mit.party.temperance")
            .RetryUntilWindowEnd()
            .Confirm("temperance", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_40282_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P3 脉冲星震波（Magical/Raidwide/Lethal）· 全大赦", "[H1] P3 Shockwave Pulsar (Magical Raidwide / Lethal) - Plenary Indulgence")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd()
            .Confirm("plenary-indulgence", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_40290_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P3 黑色光环（Physical/TankBuster/Lethal）· 水流幕(MT)", "[H1] P3 Black Halo (Physical TankBuster / Lethal) - Aquaveil [target=mt]")
            .UseCommand("mit.ally.aquaveil", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3_40290_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P3 黑色光环（Physical/TankBuster/Lethal）· 神祝祷(MT)", "[H1] P3 Black Halo (Physical TankBuster / Lethal) - Divine Benison [target=mt]")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3_40290_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P3 黑色光环（Physical/TankBuster/Lethal）· 水流幕(ST)", "[H2] P3 Black Halo (Physical TankBuster / Lethal) - Aquaveil [target=st]")
            .UseCommand("mit.ally.aquaveil", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3_40290_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P3 黑色光环（Physical/TankBuster/Lethal）· 神祝祷(ST)", "[H2] P3 Black Halo (Physical TankBuster / Lethal) - Divine Benison [target=st]")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3_40282_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P3 脉冲星震波（Magical/Raidwide/Lethal）· 全大赦", "[H1] P3 Shockwave Pulsar (Magical Raidwide / Lethal) - Plenary Indulgence")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd()
            .Confirm("plenary-indulgence", timeoutMs: 4000, phaseBound: true);
    }
}
