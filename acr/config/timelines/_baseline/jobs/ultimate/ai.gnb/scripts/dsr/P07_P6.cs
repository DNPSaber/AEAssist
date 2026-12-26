using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Gunbreaker;

public sealed class P07_P6Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p6");

        plan.AllowBurstWindow("p6", 31_927, 46_927);
        plan.AllowBurstWindow("p6", 116_852, 124_852);
        plan.AllowBurstWindow("p6", 151927, 158970);

        plan.OnMechanic("p6_27952_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P6 灭杀的誓言（Magical/TankBuster/Low）· 石之心", "[MT] P6 Mortal Vow (Magical TankBuster / Low) - Heart of Corundum")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_27970_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P6 无尽轮回（Magical/Raidwide/Lethal）· 雪仇 · 错峰雪仇", "[MT] P6 Akh Afah (Magical Raidwide / Lethal) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_27972_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P6 无尽轮回（Magical/Raidwide/Lethal）· 光之心 · 错峰90s团减", "[ST] P6 Akh Afah (Magical Raidwide / Lethal) - Heart of Light - staggered 90s party mit")
            .UseCommand("mit.party.heart_of_light")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-light", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_27945_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P6 神圣之羽（Magical/TankBuster/Low）· 石之心", "[MT] P6 Hallowed Plume (Magical TankBuster / Low) - Heart of Corundum")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_27945_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P6 神圣之羽（Magical/TankBuster/Low）· 石之心", "[ST] P6 Hallowed Plume (Magical TankBuster / Low) - Heart of Corundum")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_27965_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P6 交错吐息（Magical/TankBuster/Lethal）· 星云(Lv90同步无Lv92强化) · 可选无敌单吃/防死", "[MT] P6 Staggering Breath (Magical TankBuster / Lethal) - Nebula (no Lv92 Great Nebula trait synced Lv90) - optional invuln")
            .UseCommand("mit.self.nebula")
            .RetryUntilWindowEnd()
            .Confirm("nebula", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_27965_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P6 交错吐息（Magical/TankBuster/Lethal）· 星云(Lv90同步无Lv92强化) · 可选无敌单吃/防死", "[ST] P6 Staggering Breath (Magical TankBuster / Lethal) - Nebula (no Lv92 Great Nebula trait synced Lv90) - optional invuln")
            .UseCommand("mit.self.nebula")
            .RetryUntilWindowEnd()
            .Confirm("nebula", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_27965_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P6 交错吐息（Magical/TankBuster/Lethal）· 石之心", "[MT] P6 Staggering Breath (Magical TankBuster / Lethal) - Heart of Corundum")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_27965_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P6 交错吐息（Magical/TankBuster/Lethal）· 石之心", "[ST] P6 Staggering Breath (Magical TankBuster / Lethal) - Heart of Corundum")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_27972_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P6 无尽轮回（Magical/Raidwide/Lethal）· 光之心 · 错峰90s团减", "[MT] P6 Akh Afah (Magical Raidwide / Lethal) - Heart of Light - staggered 90s party mit")
            .UseCommand("mit.party.heart_of_light")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-light", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_27970_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P6 无尽轮回（Magical/Raidwide/Lethal）· 雪仇 · 错峰雪仇", "[MT] P6 Akh Afah (Magical Raidwide / Lethal) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_27945_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P6 神圣之羽（Magical/TankBuster/Lethal）· 铁壁 · 可选无敌单吃/防死", "[MT] P6 Hallowed Plume (Magical TankBuster / Lethal) - Rampart - optional invuln")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_27945_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P6 神圣之羽（Magical/TankBuster/Lethal）· 铁壁 · 可选无敌单吃/防死", "[ST] P6 Hallowed Plume (Magical TankBuster / Lethal) - Rampart - optional invuln")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_27945_2", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P6 神圣之羽（Magical/TankBuster/Lethal）· 石之心", "[MT] P6 Hallowed Plume (Magical TankBuster / Lethal) - Heart of Corundum")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_27945_2", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P6 神圣之羽（Magical/TankBuster/Lethal）· 石之心", "[ST] P6 Hallowed Plume (Magical TankBuster / Lethal) - Heart of Corundum")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_27967_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P6 圣力俯冲（Magical/Raidwide/Lethal）· 光之心 · 错峰90s团减", "[ST] P6 Cauterize (Magical Raidwide / Lethal) - Heart of Light - staggered 90s party mit")
            .UseCommand("mit.party.heart_of_light")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-light", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_29752_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P6 异史终结（Magical/Raidwide/Lethal）· 光之心 · 错峰90s团减", "[MT] P6 Alternative End (Magical Raidwide / Lethal) - Heart of Light - staggered 90s party mit")
            .UseCommand("mit.party.heart_of_light")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-light", timeoutMs: 4000, phaseBound: true);
    }
}
