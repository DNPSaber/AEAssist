using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dmad.DarkKnight;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.DeclareOption("tank_swap", "自动换T (挑衅/退避)", "on", "on", "off");

        plan.AllowBurstWindow("p1", 5000, 20000);
        plan.AllowBurstWindow("p1", 65000, 73000);
        plan.AllowBurstWindow("p1", 125000, 140000);
        plan.AllowBurstWindow("p1", 185000, 193000);

        plan.OnMechanic("p1_50179_1", TimelineAnchor.Impact, leadMs: 3400, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P1 恶狠狠毁荡（Magical/TankBuster/Lethal）· 挑衅 · 换T挑衅（full-swap，受 tank_swap 控制）", "[ST] P1 Revolting Ruin III (Magical TankBuster / Lethal) - Provoke - tank swap Provoke (full-swap; gated by tank_swap)")
            .Run(TrySwapProvoke);

        plan.OnMechanic("p1_50179_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1 恶狠狠毁荡（Magical/TankBuster/Lethal）· 铁壁 · 可选无敌单吃 · 可选行尸走肉单吃", "[MT] P1 Revolting Ruin III (Magical TankBuster / Lethal) - Rampart - optional invuln - optional Living Dead")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_50179_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1 恶狠狠毁荡（Magical/TankBuster/Lethal）· 至黑之夜 · 可选无敌单吃", "[MT] P1 Revolting Ruin III (Magical TankBuster / Lethal) - The Blackest Night - optional invuln")
            .UseCommand("mit.self.blackest_night")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_50179_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P1 恶狠狠毁荡（Magical/TankBuster/Lethal）· 至黑之夜(COTANK) · 支援主T", "[ST] P1 Revolting Ruin III (Magical TankBuster / Lethal) - The Blackest Night [target=cotank] - support co-tank")
            .UseCommand("mit.ally.blackest_night", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_50179_1", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1 恶狠狠毁荡（Magical/TankBuster/Lethal）· 退避 · 换T退避给ST（受 tank_swap 控制）", "[MT] P1 Revolting Ruin III (Magical TankBuster / Lethal) - Shirk - tank swap Shirk to ST (gated by tank_swap)")
            .Run(TrySwapShirk);

        plan.OnMechanic("p1_50401_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P1 恶狠狠毁荡（Magical/TankBuster/Lethal）· 弃明投暗", "[ST] P1 Revolting Ruin III (Magical TankBuster / Lethal) - Dark Mind")
            .UseCommand("mit.self.dark_mind")
            .RetryUntilWindowEnd()
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_47786_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1 爆炸（Magical/MultiHit/Lethal）· 暗黑布道 · 错峰90s团减", "[MT] P1 Explosion (Magical MultiHit / Lethal) - Dark Missionary - staggered 90s party mit")
            .UseCommand("mit.party.dark_missionary")
            .RetryUntilWindowEnd()
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_47786_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1 爆炸（Magical/MultiHit/Lethal）· 雪仇 · 错峰雪仇", "[MT] P1 Explosion (Magical MultiHit / Lethal) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_50722_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P1 制裁之光（Magical/Raidwide/Lethal）· 暗黑布道 · 错峰90s团减", "[ST] P1 Light of Judgment (Magical Raidwide / Lethal) - Dark Missionary - staggered 90s party mit")
            .UseCommand("mit.party.dark_missionary")
            .RetryUntilWindowEnd()
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_50722_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P1 制裁之光（Magical/Raidwide/Lethal）· 雪仇 · 错峰雪仇", "[ST] P1 Light of Judgment (Magical Raidwide / Lethal) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_49739_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1 超驱动（Magical/TankBuster/Lethal）· 暗影墙 · 可选行尸走肉单吃", "[MT] P1 Hyperdrive (Magical TankBuster / Lethal) - Shadowed Vigil - optional Living Dead")
            .UseCommand("mit.self.shadow_wall")
            .RetryUntilWindowEnd()
            .Confirm("shadow-wall", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_49739_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1 超驱动（Magical/TankBuster/Lethal）· 至黑之夜", "[MT] P1 Hyperdrive (Magical TankBuster / Lethal) - The Blackest Night")
            .UseCommand("mit.self.blackest_night")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_49739_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P1 超驱动（Magical/TankBuster/Lethal）· 至黑之夜(COTANK) · 支援主T", "[ST] P1 Hyperdrive (Magical TankBuster / Lethal) - The Blackest Night [target=cotank] - support co-tank")
            .UseCommand("mit.ally.blackest_night", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_50179_2", TimelineAnchor.Impact, leadMs: 4200, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1 恶狠狠毁荡（Magical/TankBuster/Lethal）· 挑衅 · 换T挑衅（full-swap，受 tank_swap 控制）", "[MT] P1 Revolting Ruin III (Magical TankBuster / Lethal) - Provoke - tank swap Provoke (full-swap; gated by tank_swap)")
            .Run(TrySwapProvoke);

        plan.OnMechanic("p1_50179_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P1 恶狠狠毁荡（Magical/TankBuster/Lethal）· 铁壁 · 可选无敌单吃(FFLogs 67%) · 可选行尸走肉单吃", "[ST] P1 Revolting Ruin III (Magical TankBuster / Lethal) - Rampart - optional invuln (FFLogs 67%) - optional Living Dead")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_50179_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1 恶狠狠毁荡（Magical/TankBuster/Lethal）· 至黑之夜(COTANK) · 支援副T", "[MT] P1 Revolting Ruin III (Magical TankBuster / Lethal) - The Blackest Night [target=cotank] - support co-tank")
            .UseCommand("mit.ally.blackest_night", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_50179_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P1 恶狠狠毁荡（Magical/TankBuster/Lethal）· 至黑之夜 · 可选无敌单吃(FFLogs 67%)", "[ST] P1 Revolting Ruin III (Magical TankBuster / Lethal) - The Blackest Night - optional invuln (FFLogs 67%)")
            .UseCommand("mit.self.blackest_night")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_50179_2", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P1 恶狠狠毁荡（Magical/TankBuster/Lethal）· 退避 · 换T退避给MT（受 tank_swap 控制）", "[ST] P1 Revolting Ruin III (Magical TankBuster / Lethal) - Shirk - tank swap Shirk to MT (gated by tank_swap)")
            .Run(TrySwapShirk);

        plan.OnMechanic("p1_50401_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1 恶狠狠毁荡（Magical/TankBuster/Lethal）· 弃明投暗", "[MT] P1 Revolting Ruin III (Magical TankBuster / Lethal) - Dark Mind")
            .UseCommand("mit.self.dark_mind")
            .RetryUntilWindowEnd()
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_50722_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1 制裁之光（Magical/Raidwide/Lethal）· 雪仇 · 错峰雪仇", "[MT] P1 Light of Judgment (Magical Raidwide / Lethal) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_49739_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1 超驱动（Magical/TankBuster/Lethal）· 铁壁 · 可选无敌(FFLogs 67%) · 可选行尸走肉单吃", "[MT] P1 Hyperdrive (Magical TankBuster / Lethal) - Rampart - optional invuln (FFLogs 67%) - optional Living Dead")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_49739_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1 超驱动（Magical/TankBuster/Lethal）· 至黑之夜 · 可选无敌(FFLogs 67%)", "[MT] P1 Hyperdrive (Magical TankBuster / Lethal) - The Blackest Night - optional invuln (FFLogs 67%)")
            .UseCommand("mit.self.blackest_night")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_49739_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P1 超驱动（Magical/TankBuster/Lethal）· 至黑之夜(COTANK) · 支援主T", "[ST] P1 Hyperdrive (Magical TankBuster / Lethal) - The Blackest Night [target=cotank] - support co-tank")
            .UseCommand("mit.ally.blackest_night", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();
    }

    private static void TrySwapProvoke(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (!ctx.GetOptionEquals("tank_swap", "on"))
            return;
        ctx.InvokeCommand("util.provoke");
    }

    private static void TrySwapShirk(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (!ctx.GetOptionEquals("tank_swap", "on"))
            return;
        ctx.InvokeCommand("ShirkOtherTank");
    }
}
