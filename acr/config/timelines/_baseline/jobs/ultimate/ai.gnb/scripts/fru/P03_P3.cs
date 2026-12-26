using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Fru.Gunbreaker;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3", "p3-end");

        plan.AllowBurstWindow("p3", 53172, 68172);
        plan.AllowBurstWindow("p3", 105432, 113432);

        plan.OnMechanic("p3_40266_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 时间压缩·绝（Magical/Raidwide/Lethal）· 光之心 · 错峰90s魔减", "[ST] P3 Ultimate Relativity (Magical Raidwide / Lethal) - Heart of Light - staggered 90s magic party mit")
            .UseCommand("mit.party.heart_of_light")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-light", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_40266_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 时间压缩·绝（Magical/Raidwide/Lethal）· 雪仇 · 错峰雪仇", "[ST] P3 Ultimate Relativity (Magical Raidwide / Lethal) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_40277_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 黑暗神圣（Magical/Raidwide/Lethal）· 雪仇 · 错峰雪仇", "[MT] P3 Dark Unholy (Magical Raidwide / Lethal) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_40290_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 黑色光环（Physical/TankBuster/Lethal）· 大星云", "[MT] P3 Black Halo (Physical TankBuster / Lethal) - Great Nebula")
            .UseCommand("mit.self.nebula")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3_40290_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 黑色光环（Physical/TankBuster/Lethal）· 铁壁", "[MT] P3 Black Halo (Physical TankBuster / Lethal) - Rampart")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_40290_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 黑色光环（Physical/TankBuster/Lethal）· 伪装", "[MT] P3 Black Halo (Physical TankBuster / Lethal) - Camouflage")
            .UseCommand("mit.self.camouflage")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3_40290_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 黑色光环（Physical/TankBuster/Lethal）· 刚玉之心", "[MT] P3 Black Halo (Physical TankBuster / Lethal) - Heart of Corundum")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3_40290_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 黑色光环（Physical/TankBuster/Lethal）· 铁壁", "[ST] P3 Black Halo (Physical TankBuster / Lethal) - Rampart")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_40290_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 黑色光环（Physical/TankBuster/Lethal）· 极光(COTANK) · 支援主T", "[ST] P3 Black Halo (Physical TankBuster / Lethal) - Aurora [target=cotank] - support MT")
            .UseCommand("mit.ally.aurora", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3_40290_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 黑色光环（Physical/TankBuster/Lethal）· 刚玉之心(COTANK) · 支援主T", "[ST] P3 Black Halo (Physical TankBuster / Lethal) - Heart of Corundum [target=cotank] - support MT")
            .UseCommand("mit.ally.heart_of_corundum", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3_40182_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 暗夜舞蹈（Physical/TankBuster/Lethal）· 刚玉之心(COTANK) · 支援副T", "[MT] P3 Darkest Dance (Physical TankBuster / Lethal) - Heart of Corundum [target=cotank] - support ST")
            .UseCommand("mit.ally.heart_of_corundum", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3_40182_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 暗夜舞蹈（Physical/TankBuster/Lethal）· 刚玉之心", "[ST] P3 Darkest Dance (Physical TankBuster / Lethal) - Heart of Corundum")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3_40282_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 脉冲星震波（Magical/Raidwide/Lethal）· 光之心 · 错峰90s魔减", "[MT] P3 Shockwave Pulsar (Magical Raidwide / Lethal) - Heart of Light - staggered 90s magic party mit")
            .UseCommand("mit.party.heart_of_light")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-light", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_40282_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 脉冲星震波（Magical/Raidwide/Lethal）· 雪仇 · 错峰雪仇", "[ST] P3 Shockwave Pulsar (Magical Raidwide / Lethal) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_40335_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 记忆终结（Magical/Raidwide/Lethal）· 雪仇 · 错峰雪仇", "[MT] P3 Memory's End (Magical Raidwide / Lethal) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_40335_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 记忆终结（Magical/Raidwide/Lethal）· 光之心 · 错峰90s魔减", "[ST] P3 Memory's End (Magical Raidwide / Lethal) - Heart of Light - staggered 90s magic party mit")
            .UseCommand("mit.party.heart_of_light")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-light", timeoutMs: 4000, phaseBound: true);
    }
}
