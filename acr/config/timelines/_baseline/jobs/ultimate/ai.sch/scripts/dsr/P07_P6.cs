using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Scholar;

public sealed class P07_P6Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p6");

        plan.AllowBurstWindow("p6", 31927, 46927);
        plan.AllowBurstWindow("p6", 151927, 158970);

        plan.OnMechanic("p6_27970_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P6 无尽轮回（Magical/Raidwide/Lethal）· 野战治疗阵", "[H1] P6 Akh Afah (Magical Raidwide / Lethal) - Sacred Soil")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p6_27972_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P6 无尽轮回（Magical/Raidwide/Lethal）· 异想的幻光", "[H2] P6 Akh Afah (Magical Raidwide / Lethal) - Fey Illumination")
            .UseCommand("mit.party.fey_illumination")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p6_27945_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P6 神圣之羽（Magical/TankBuster/Low）· 深谋远虑之策(MT)", "[H1] P6 Hallowed Plume (Magical TankBuster / Low) - Excogitation [target=mt]")
            .UseCommand("mit.ally.excogitation", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p6_27945_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P6 神圣之羽（Magical/TankBuster/Low）· 深谋远虑之策(ST)", "[H2] P6 Hallowed Plume (Magical TankBuster / Low) - Excogitation [target=st]")
            .UseCommand("mit.ally.excogitation", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p6_27974_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P6 死亡轮回（Magical/Raidwide/High）· 野战治疗阵", "[H1] P6 Akh Morn (Magical Raidwide / High) - Sacred Soil")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p6_27965_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P6 交错吐息（Magical/TankBuster/Lethal）· 生命回生法(MT)", "[H1] P6 Staggering Breath (Magical TankBuster / Lethal) - Protraction [target=mt]")
            .UseCommand("mit.ally.protraction", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p6_27965_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P6 交错吐息（Magical/TankBuster/Lethal）· 生命回生法(ST)", "[H2] P6 Staggering Breath (Magical TankBuster / Lethal) - Protraction [target=st]")
            .UseCommand("mit.ally.protraction", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p6_27970_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P6 无尽轮回（Magical/Raidwide/Lethal）· 野战治疗阵", "[H1] P6 Akh Afah (Magical Raidwide / Lethal) - Sacred Soil")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p6_27972_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P6 无尽轮回（Magical/Raidwide/Lethal）· 炽天召唤", "[H2] P6 Akh Afah (Magical Raidwide / Lethal) - Summon Seraph")
            .UseCommand("mit.party.seraph")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p6_27945_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P6 神圣之羽（Magical/TankBuster/Lethal）· 深谋远虑之策(MT)", "[H1] P6 Hallowed Plume (Magical TankBuster / Lethal) - Excogitation [target=mt]")
            .UseCommand("mit.ally.excogitation", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p6_27945_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P6 神圣之羽（Magical/TankBuster/Lethal）· 深谋远虑之策(ST)", "[H2] P6 Hallowed Plume (Magical TankBuster / Lethal) - Excogitation [target=st]")
            .UseCommand("mit.ally.excogitation", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p6_27967_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P6 圣力俯冲（Magical/Raidwide/Lethal）· 野战治疗阵", "[H1] P6 Cauterize (Magical Raidwide / Lethal) - Sacred Soil")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p6_26810_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P6 苦闷怒嚎（Magical/Raidwide/High）· 野战治疗阵", "[H2] P6 Resentment (Magical Raidwide / High) - Sacred Soil")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p6_29752_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P6 异史终结（Magical/Raidwide/Lethal）· 野战治疗阵", "[H1] P6 Alternative End (Magical Raidwide / Lethal) - Sacred Soil")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p6_29752_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P6 异史终结（Magical/Raidwide/Lethal）· 疾风怒涛之计", "[H2] P6 Alternative End (Magical Raidwide / Lethal) - Expedient")
            .UseCommand("mit.party.expedient")
            .RetryUntilWindowEnd()
            .Confirm("expedient", timeoutMs: 4000, phaseBound: true);
    }
}
