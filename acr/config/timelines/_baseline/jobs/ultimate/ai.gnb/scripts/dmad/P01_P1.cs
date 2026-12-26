using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dmad.Gunbreaker;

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
            .Note("[MT] P1 恶狠狠毁荡（Magical/TankBuster/Lethal）· 铁壁 · 可选无敌单吃 · 可选超火流星单吃", "[MT] P1 Revolting Ruin III (Magical TankBuster / Lethal) - Rampart - optional invuln - optional Superbolide")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_50179_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1 恶狠狠毁荡（Magical/TankBuster/Lethal）· 刚玉之心 · 可选无敌单吃", "[MT] P1 Revolting Ruin III (Magical TankBuster / Lethal) - Heart of Corundum - optional invuln")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_50179_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P1 恶狠狠毁荡（Magical/TankBuster/Lethal）· 刚玉之心(COTANK) · 支援主T", "[ST] P1 Revolting Ruin III (Magical TankBuster / Lethal) - Heart of Corundum [target=cotank] - support co-tank")
            .UseCommand("mit.ally.heart_of_corundum", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_50179_1", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1 恶狠狠毁荡（Magical/TankBuster/Lethal）· 退避 · 换T退避给ST（受 tank_swap 控制）", "[MT] P1 Revolting Ruin III (Magical TankBuster / Lethal) - Shirk - tank swap Shirk to ST (gated by tank_swap)")
            .Run(TrySwapShirk);

        plan.OnMechanic("p1_47786_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1 爆炸（Magical/MultiHit/Lethal）· 光之心 · 错峰90s团减", "[MT] P1 Explosion (Magical MultiHit / Lethal) - Heart of Light - staggered 90s party mit")
            .UseCommand("mit.party.heart_of_light")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-light", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_47786_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1 爆炸（Magical/MultiHit/Lethal）· 雪仇 · 错峰雪仇", "[MT] P1 Explosion (Magical MultiHit / Lethal) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_50722_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P1 制裁之光（Magical/Raidwide/Lethal）· 光之心 · 错峰90s团减", "[ST] P1 Light of Judgment (Magical Raidwide / Lethal) - Heart of Light - staggered 90s party mit")
            .UseCommand("mit.party.heart_of_light")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-light", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_50722_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P1 制裁之光（Magical/Raidwide/Lethal）· 雪仇 · 错峰雪仇", "[ST] P1 Light of Judgment (Magical Raidwide / Lethal) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_49739_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1 超驱动（Magical/TankBuster/Lethal）· 大星云 · 可选超火流星单吃", "[MT] P1 Hyperdrive (Magical TankBuster / Lethal) - Great Nebula - optional Superbolide")
            .UseCommand("mit.self.nebula")
            .RetryUntilWindowEnd()
            .Confirm("nebula", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_49739_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1 超驱动（Magical/TankBuster/Lethal）· 刚玉之心", "[MT] P1 Hyperdrive (Magical TankBuster / Lethal) - Heart of Corundum")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_49739_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P1 超驱动（Magical/TankBuster/Lethal）· 刚玉之心(COTANK) · 支援主T", "[ST] P1 Hyperdrive (Magical TankBuster / Lethal) - Heart of Corundum [target=cotank] - support co-tank")
            .UseCommand("mit.ally.heart_of_corundum", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_50179_2", TimelineAnchor.Impact, leadMs: 4200, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1 恶狠狠毁荡（Magical/TankBuster/Lethal）· 挑衅 · 换T挑衅（full-swap，受 tank_swap 控制）", "[MT] P1 Revolting Ruin III (Magical TankBuster / Lethal) - Provoke - tank swap Provoke (full-swap; gated by tank_swap)")
            .Run(TrySwapProvoke);

        plan.OnMechanic("p1_50179_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P1 恶狠狠毁荡（Magical/TankBuster/Lethal）· 铁壁 · 可选无敌单吃(FFLogs 67%) · 可选超火流星单吃", "[ST] P1 Revolting Ruin III (Magical TankBuster / Lethal) - Rampart - optional invuln (FFLogs 67%) - optional Superbolide")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_50179_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1 恶狠狠毁荡（Magical/TankBuster/Lethal）· 刚玉之心(COTANK) · 支援副T", "[MT] P1 Revolting Ruin III (Magical TankBuster / Lethal) - Heart of Corundum [target=cotank] - support co-tank")
            .UseCommand("mit.ally.heart_of_corundum", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_50179_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P1 恶狠狠毁荡（Magical/TankBuster/Lethal）· 刚玉之心 · 可选无敌单吃(FFLogs 67%)", "[ST] P1 Revolting Ruin III (Magical TankBuster / Lethal) - Heart of Corundum - optional invuln (FFLogs 67%)")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_50179_2", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P1 恶狠狠毁荡（Magical/TankBuster/Lethal）· 退避 · 换T退避给MT（受 tank_swap 控制）", "[ST] P1 Revolting Ruin III (Magical TankBuster / Lethal) - Shirk - tank swap Shirk to MT (gated by tank_swap)")
            .Run(TrySwapShirk);

        plan.OnMechanic("p1_50722_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1 制裁之光（Magical/Raidwide/Lethal）· 雪仇 · 错峰雪仇", "[MT] P1 Light of Judgment (Magical Raidwide / Lethal) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_49739_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1 超驱动（Magical/TankBuster/Lethal）· 铁壁 · 可选无敌(FFLogs 67%) · 可选超火流星单吃", "[MT] P1 Hyperdrive (Magical TankBuster / Lethal) - Rampart - optional invuln (FFLogs 67%) - optional Superbolide")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_49739_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1 超驱动（Magical/TankBuster/Lethal）· 刚玉之心 · 可选无敌(FFLogs 67%)", "[MT] P1 Hyperdrive (Magical TankBuster / Lethal) - Heart of Corundum - optional invuln (FFLogs 67%)")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_49739_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P1 超驱动（Magical/TankBuster/Lethal）· 刚玉之心(COTANK) · 支援主T", "[ST] P1 Hyperdrive (Magical TankBuster / Lethal) - Heart of Corundum [target=cotank] - support co-tank")
            .UseCommand("mit.ally.heart_of_corundum", "target", TimelineValue.FromUtf8String("cotank"))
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
