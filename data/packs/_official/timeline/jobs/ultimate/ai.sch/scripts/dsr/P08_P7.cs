using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Scholar;

public sealed class P08_P7Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p7");

        plan.HoldBurstWindow("p7", 29754, 84086);
        plan.AllowBurstWindow("p7", 84086, 99086);
        plan.AllowBurstWindow("p7", 204086, 219086);

        plan.OnMechanic("p7_28063_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P7 三剑一体（Magical/TankBuster/High）· 生命回生法(MT)", "[H1] P7 Trinity (Magical TankBuster / High) - Protraction [target=mt]")
            .UseCommand("mit.ally.protraction", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p7_28063_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P7 三剑一体（Magical/TankBuster/High）· 生命回生法(ST)", "[H2] P7 Trinity (Magical TankBuster / High) - Protraction [target=st]")
            .UseCommand("mit.ally.protraction", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p7_29453_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P7 死亡轮回剑（Magical/Raidwide/High）· 野战治疗阵", "[H1] P7 Akh Morn's Edge (Magical Raidwide / High) - Sacred Soil")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p7_28114_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P7 十亿核爆剑（Magical/Raidwide/Lethal）· 异想的幻光", "[H2] P7 Gigaflare's Edge (Magical Raidwide / Lethal) - Fey Illumination")
            .UseCommand("mit.party.fey_illumination")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p7_28115_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P7 十亿核爆剑（Magical/Raidwide/Lethal）· 炽天召唤", "[H1] P7 Gigaflare's Edge (Magical Raidwide / Lethal) - Summon Seraph")
            .UseCommand("mit.party.seraph")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p7_28115_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P7 十亿核爆剑（Magical/Raidwide/Lethal）· 野战治疗阵", "[H2] P7 Gigaflare's Edge (Magical Raidwide / Lethal) - Sacred Soil")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p7_28063_5", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P7 三剑一体（Magical/TankBuster/High）· 深谋远虑之策(MT)", "[H1] P7 Trinity (Magical TankBuster / High) - Excogitation [target=mt]")
            .UseCommand("mit.ally.excogitation", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p7_28063_5", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P7 三剑一体（Magical/TankBuster/High）· 深谋远虑之策(ST)", "[H2] P7 Trinity (Magical TankBuster / High) - Excogitation [target=st]")
            .UseCommand("mit.ally.excogitation", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p7_29453_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P7 死亡轮回剑（Magical/Raidwide/Low）· 野战治疗阵", "[H1] P7 Akh Morn's Edge (Magical Raidwide / Low) - Sacred Soil")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p7_28063_9", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P7 三剑一体（Magical/TankBuster/High）· 生命回生法(MT)", "[H1] P7 Trinity (Magical TankBuster / High) - Protraction [target=mt]")
            .UseCommand("mit.ally.protraction", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p7_28063_9", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P7 三剑一体（Magical/TankBuster/High）· 生命回生法(ST)", "[H2] P7 Trinity (Magical TankBuster / High) - Protraction [target=st]")
            .UseCommand("mit.ally.protraction", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p7_28058_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P7 十亿核爆剑（Magical/Raidwide/Lethal）· 野战治疗阵", "[H2] P7 Gigaflare's Edge (Magical Raidwide / Lethal) - Sacred Soil")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p7_28115_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P7 十亿核爆剑（Magical/Raidwide/High）· 炽天附体(Lv100技能，Lv90同步不可用)", "[H2] P7 Gigaflare's Edge (Magical Raidwide / High) - Seraphism (Lv100 skill, N/A synced Lv90)")
            .UseCommand("mit.party.seraphism")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p7_28063_13", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P7 三剑一体（Magical/TankBuster/High）· 深谋远虑之策(MT)", "[H1] P7 Trinity (Magical TankBuster / High) - Excogitation [target=mt]")
            .UseCommand("mit.ally.excogitation", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p7_28063_13", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P7 三剑一体（Magical/TankBuster/High）· 深谋远虑之策(ST)", "[H2] P7 Trinity (Magical TankBuster / High) - Excogitation [target=st]")
            .UseCommand("mit.ally.excogitation", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p7_29453_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P7 死亡轮回剑（Magical/Raidwide/Medium）· 异想的幻光", "[H2] P7 Akh Morn's Edge (Magical Raidwide / Medium) - Fey Illumination")
            .UseCommand("mit.party.fey_illumination")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p7_29453_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P7 死亡轮回剑（Magical/Raidwide/Medium）· 野战治疗阵", "[H1] P7 Akh Morn's Edge (Magical Raidwide / Medium) - Sacred Soil")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();
    }
}
