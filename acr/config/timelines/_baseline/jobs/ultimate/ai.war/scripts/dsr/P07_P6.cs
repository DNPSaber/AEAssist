using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Warrior;

public sealed class P07_P6Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p6");

        plan.AllowBurstWindow("p6", 31927, 46927);
        plan.AllowBurstWindow("p6", 116852, 124852);
        plan.AllowBurstWindow("p6", 151927, 158970);

        plan.OnMechanic("p6_27952_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P6 灭杀的誓言（Magical/TankBuster/Low）· 原初的血气", "[MT] P6 Mortal Vow (Magical TankBuster / Low) - Bloodwhetting")
            .UseCommand("mit.self.bloodwhetting")
            .RetryUntilWindowEnd()
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_27970_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P6 无尽轮回（Magical/Raidwide/Lethal）· 雪仇 · 错峰雪仇", "[MT] P6 Akh Afah (Magical Raidwide / Lethal) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_27972_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P6 无尽轮回（Magical/Raidwide/Lethal）· 摆脱 · 错峰90s团减", "[ST] P6 Akh Afah (Magical Raidwide / Lethal) - Shake It Off - staggered 90s party mit")
            .UseCommand("mit.party.shake_it_off")
            .RetryUntilWindowEnd()
            .Confirm("shake-it-off", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_27945_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P6 神圣之羽（Magical/TankBuster/Low）· 原初的血气", "[MT] P6 Hallowed Plume (Magical TankBuster / Low) - Bloodwhetting")
            .UseCommand("mit.self.bloodwhetting")
            .RetryUntilWindowEnd()
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_27945_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P6 神圣之羽（Magical/TankBuster/Low）· 原初的血气", "[ST] P6 Hallowed Plume (Magical TankBuster / Low) - Bloodwhetting")
            .UseCommand("mit.self.bloodwhetting")
            .RetryUntilWindowEnd()
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_27965_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P6 交错吐息（Magical/TankBuster/Lethal）· 复仇(Lv90同步无Lv92强化) · 可选无敌单吃/防死", "[MT] P6 Staggering Breath (Magical TankBuster / Lethal) - Vengeance (no Lv92 Damnation trait synced Lv90) - optional invuln")
            .UseCommand("mit.self.vengeance")
            .RetryUntilWindowEnd()
            .Confirm("vengeance", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_27965_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P6 交错吐息（Magical/TankBuster/Lethal）· 复仇(Lv90同步无Lv92强化) · 可选无敌单吃/防死", "[ST] P6 Staggering Breath (Magical TankBuster / Lethal) - Vengeance (no Lv92 Damnation trait synced Lv90) - optional invuln")
            .UseCommand("mit.self.vengeance")
            .RetryUntilWindowEnd()
            .Confirm("vengeance", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_27965_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P6 交错吐息（Magical/TankBuster/Lethal）· 原初的血气", "[MT] P6 Staggering Breath (Magical TankBuster / Lethal) - Bloodwhetting")
            .UseCommand("mit.self.bloodwhetting")
            .RetryUntilWindowEnd()
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_27965_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P6 交错吐息（Magical/TankBuster/Lethal）· 原初的血气", "[ST] P6 Staggering Breath (Magical TankBuster / Lethal) - Bloodwhetting")
            .UseCommand("mit.self.bloodwhetting")
            .RetryUntilWindowEnd()
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_27970_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P6 无尽轮回（Magical/Raidwide/Lethal）· 雪仇 · 错峰雪仇", "[MT] P6 Akh Afah (Magical Raidwide / Lethal) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_27972_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P6 无尽轮回（Magical/Raidwide/Lethal）· 摆脱 · 错峰90s团减", "[MT] P6 Akh Afah (Magical Raidwide / Lethal) - Shake It Off - staggered 90s party mit")
            .UseCommand("mit.party.shake_it_off")
            .RetryUntilWindowEnd()
            .Confirm("shake-it-off", timeoutMs: 4000, phaseBound: true);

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
            .Note("[MT] P6 神圣之羽（Magical/TankBuster/Lethal）· 原初的血气", "[MT] P6 Hallowed Plume (Magical TankBuster / Lethal) - Bloodwhetting")
            .UseCommand("mit.self.bloodwhetting")
            .RetryUntilWindowEnd()
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_27945_2", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P6 神圣之羽（Magical/TankBuster/Lethal）· 原初的血气", "[ST] P6 Hallowed Plume (Magical TankBuster / Lethal) - Bloodwhetting")
            .UseCommand("mit.self.bloodwhetting")
            .RetryUntilWindowEnd()
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_27967_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P6 圣力俯冲（Magical/Raidwide/Lethal）· 摆脱 · 错峰90s团减", "[ST] P6 Cauterize (Magical Raidwide / Lethal) - Shake It Off - staggered 90s party mit")
            .UseCommand("mit.party.shake_it_off")
            .RetryUntilWindowEnd()
            .Confirm("shake-it-off", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_29752_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P6 异史终结（Magical/Raidwide/Lethal）· 摆脱 · 错峰90s团减", "[MT] P6 Alternative End (Magical Raidwide / Lethal) - Shake It Off - staggered 90s party mit")
            .UseCommand("mit.party.shake_it_off")
            .RetryUntilWindowEnd()
            .Confirm("shake-it-off", timeoutMs: 4000, phaseBound: true);
    }
}
