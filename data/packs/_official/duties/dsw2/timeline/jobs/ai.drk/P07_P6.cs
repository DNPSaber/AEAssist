using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.DarkKnight;

public sealed class P07_P6Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey TbnKey = new("the-blackest-night");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p6");

        plan.AllowBurstWindow("p6", 31927, 46927);
        plan.AllowBurstWindow("p6", 116852, 124852);
        plan.AllowBurstWindow("p6", 151927, 158970);

        plan.OnMechanic("p6_27952_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P6 灭杀的誓言（Magical/TankBuster/Low）· 至黑之夜", "[MT] P6 Mortal Vow (Magical TankBuster / Low) - The Blackest Night")
            .Run(TryTbnSelf);

        plan.OnMechanic("p6_27970_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P6 无尽轮回（Magical/Raidwide/Lethal）· 雪仇 · 错峰雪仇", "[MT] P6 Akh Afah (Magical Raidwide / Lethal) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_27972_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P6 无尽轮回（Magical/Raidwide/Lethal）· 暗黑布道 · 错峰90s团减", "[ST] P6 Akh Afah (Magical Raidwide / Lethal) - Dark Missionary - staggered 90s party mit")
            .UseCommand("mit.party.dark_missionary")
            .RetryUntilWindowEnd()
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_27945_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P6 神圣之羽（Magical/TankBuster/Low）· 至黑之夜", "[MT] P6 Hallowed Plume (Magical TankBuster / Low) - The Blackest Night")
            .Run(TryTbnSelf);

        plan.OnMechanic("p6_27945_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P6 神圣之羽（Magical/TankBuster/Low）· 至黑之夜", "[ST] P6 Hallowed Plume (Magical TankBuster / Low) - The Blackest Night")
            .Run(TryTbnSelf);

        plan.OnMechanic("p6_27965_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P6 交错吐息（Magical/TankBuster/Lethal）· 暗影墙(Lv90同步无Lv92强化) · 可选无敌单吃/防死", "[MT] P6 Staggering Breath (Magical TankBuster / Lethal) - Shadow Wall (no Lv92 Vigil trait synced Lv90) - optional invuln")
            .UseCommand("mit.self.shadow_wall")
            .RetryUntilWindowEnd()
            .Confirm("shadow-wall", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_27965_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P6 交错吐息（Magical/TankBuster/Lethal）· 暗影墙(Lv90同步无Lv92强化) · 可选无敌单吃/防死", "[ST] P6 Staggering Breath (Magical TankBuster / Lethal) - Shadow Wall (no Lv92 Vigil trait synced Lv90) - optional invuln")
            .UseCommand("mit.self.shadow_wall")
            .RetryUntilWindowEnd()
            .Confirm("shadow-wall", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_27965_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P6 交错吐息（Magical/TankBuster/Lethal）· 弃明投暗", "[MT] P6 Staggering Breath (Magical TankBuster / Lethal) - Dark Mind")
            .UseCommand("mit.self.dark_mind")
            .RetryUntilWindowEnd()
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_27965_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P6 交错吐息（Magical/TankBuster/Lethal）· 弃明投暗", "[ST] P6 Staggering Breath (Magical TankBuster / Lethal) - Dark Mind")
            .UseCommand("mit.self.dark_mind")
            .RetryUntilWindowEnd()
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_27965_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P6 交错吐息（Magical/TankBuster/Lethal）· 至黑之夜", "[MT] P6 Staggering Breath (Magical TankBuster / Lethal) - The Blackest Night")
            .Run(TryTbnSelf);

        plan.OnMechanic("p6_27965_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P6 交错吐息（Magical/TankBuster/Lethal）· 至黑之夜", "[ST] P6 Staggering Breath (Magical TankBuster / Lethal) - The Blackest Night")
            .Run(TryTbnSelf);

        plan.OnMechanic("p6_27972_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P6 无尽轮回（Magical/Raidwide/Lethal）· 暗黑布道 · 错峰90s团减", "[MT] P6 Akh Afah (Magical Raidwide / Lethal) - Dark Missionary - staggered 90s party mit")
            .UseCommand("mit.party.dark_missionary")
            .RetryUntilWindowEnd()
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);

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
            .Note("[MT] P6 神圣之羽（Magical/TankBuster/Lethal）· 至黑之夜", "[MT] P6 Hallowed Plume (Magical TankBuster / Lethal) - The Blackest Night")
            .Run(TryTbnSelf);

        plan.OnMechanic("p6_27945_2", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P6 神圣之羽（Magical/TankBuster/Lethal）· 至黑之夜", "[ST] P6 Hallowed Plume (Magical TankBuster / Lethal) - The Blackest Night")
            .Run(TryTbnSelf);

        plan.OnMechanic("p6_27967_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P6 圣力俯冲（Magical/Raidwide/Lethal）· 暗黑布道 · 错峰90s团减", "[ST] P6 Cauterize (Magical Raidwide / Lethal) - Dark Missionary - staggered 90s party mit")
            .UseCommand("mit.party.dark_missionary")
            .RetryUntilWindowEnd()
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_29752_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P6 异史终结（Magical/Raidwide/Lethal）· 暗黑布道 · 错峰90s团减", "[MT] P6 Alternative End (Magical Raidwide / Lethal) - Dark Missionary - staggered 90s party mit")
            .UseCommand("mit.party.dark_missionary")
            .RetryUntilWindowEnd()
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);
    }

    private static void TryTbnSelf(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.Player.CurrentMp >= 3000 && FrameQuery.ActionReady(in frame, TbnKey))
            ctx.InvokeCommand("mit.self.blackest_night");
    }
}
