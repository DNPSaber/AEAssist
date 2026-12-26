using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Fru.Gunbreaker;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.DeclareOption("tank_swap", "自动换T (挑衅/退避)", "on", "on", "off");

        plan.AllowBurstWindow("p1", 5000, 20000);
        plan.AllowBurstWindow("p1", 125000, 140000);

        plan.OnMechanic("p1_40149_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1 罪雷（Magical/MultiHit/High）· 雪仇 · 错峰雪仇", "[MT] P1 Sinsmite (Magical MultiHit / High) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_40168_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1 连锁爆印铭刻（Magical/TankBuster/Lethal）· 铁壁 · 可选无敌处理", "[MT] P1 Powder Mark Trail (Magical TankBuster / Lethal) - Rampart - optional invuln")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_40168_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1 连锁爆印铭刻（Magical/TankBuster/Lethal）· 刚玉之心 · 可选无敌处理", "[MT] P1 Powder Mark Trail (Magical TankBuster / Lethal) - Heart of Corundum - optional invuln")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_40168_1", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1 连锁爆印铭刻（Magical/TankBuster/Lethal）· 退避 · 换T退避（受 tank_swap 控制）", "[MT] P1 Powder Mark Trail (Magical TankBuster / Lethal) - Shirk - tank swap Shirk (gated by tank_swap)")
            .Run(TrySwapShirk);

        plan.OnMechanic("p1_40168_1", TimelineAnchor.Impact, leadMs: 3200, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P1 连锁爆印铭刻（Magical/TankBuster/Lethal）· 挑衅 · 换T挑衅（受 tank_swap 控制）", "[ST] P1 Powder Mark Trail (Magical TankBuster / Lethal) - Provoke - tank swap Provoke (gated by tank_swap)")
            .Run(TrySwapProvoke);

        plan.OnMechanic("p1_40168_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P1 连锁爆印铭刻（Magical/TankBuster/Lethal）· 铁壁 · 可选无敌处理", "[ST] P1 Powder Mark Trail (Magical TankBuster / Lethal) - Rampart - optional invuln")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_40168_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P1 连锁爆印铭刻（Magical/TankBuster/Lethal）· 极光(COTANK) · 支援主T", "[ST] P1 Powder Mark Trail (Magical TankBuster / Lethal) - Aurora [target=cotank] - support MT")
            .UseCommand("mit.ally.aurora", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_40168_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P1 连锁爆印铭刻（Magical/TankBuster/Lethal）· 刚玉之心(COTANK) · 支援主T", "[ST] P1 Powder Mark Trail (Magical TankBuster / Lethal) - Heart of Corundum [target=cotank] - support MT")
            .UseCommand("mit.ally.heart_of_corundum", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_40169_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1 爆印（Magical/TankBuster/Lethal）· 大星云", "[MT] P1 Burn Mark (Magical TankBuster / Lethal) - Great Nebula")
            .UseCommand("mit.self.nebula")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_40169_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P1 爆印（Magical/TankBuster/Lethal）· 大星云", "[ST] P1 Burn Mark (Magical TankBuster / Lethal) - Great Nebula")
            .UseCommand("mit.self.nebula")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_40170_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1 光焰圆光（Magical/Raidwide/Lethal）· 光之心 · 错峰90s魔减", "[MT] P1 Burnished Glory (Magical Raidwide / Lethal) - Heart of Light - staggered 90s magic party mit")
            .UseCommand("mit.party.heart_of_light")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-light", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_40170_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1 光焰圆光（Magical/Raidwide/Lethal）· 雪仇 · 错峰雪仇", "[MT] P1 Burnished Glory (Magical Raidwide / Lethal) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_40170_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P1 光焰圆光（Magical/Raidwide/Lethal）· 光之心 · 错峰90s魔减", "[ST] P1 Burnished Glory (Magical Raidwide / Lethal) - Heart of Light - staggered 90s magic party mit")
            .UseCommand("mit.party.heart_of_light")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-light", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_40170_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P1 光焰圆光（Magical/Raidwide/Lethal）· 雪仇 · 错峰雪仇", "[ST] P1 Burnished Glory (Magical Raidwide / Lethal) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_40168_2", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1 连锁爆印铭刻（Magical/TankBuster/Lethal）· 挑衅 · 换T挑衅（shirkOptional，无敌轴可关 tank_swap）", "[MT] P1 Powder Mark Trail (Magical TankBuster / Lethal) - Provoke - tank swap Provoke (shirkOptional; set tank_swap=off for invuln)")
            .Run(TrySwapProvoke);

        plan.OnMechanic("p1_40168_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1 连锁爆印铭刻（Magical/TankBuster/Lethal）· 刚玉之心(COTANK) · 支援副T", "[MT] P1 Powder Mark Trail (Magical TankBuster / Lethal) - Heart of Corundum [target=cotank] - support ST")
            .UseCommand("mit.ally.heart_of_corundum", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_40168_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P1 连锁爆印铭刻（Magical/TankBuster/Lethal）· 刚玉之心 · 可选无敌处理", "[ST] P1 Powder Mark Trail (Magical TankBuster / Lethal) - Heart of Corundum - optional invuln")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_40168_2", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P1 连锁爆印铭刻（Magical/TankBuster/Lethal）· 退避 · 换T退避（shirkOptional，无敌轴可关 tank_swap）", "[ST] P1 Powder Mark Trail (Magical TankBuster / Lethal) - Shirk - tank swap Shirk (shirkOptional; set tank_swap=off for invuln)")
            .Run(TrySwapShirk);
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
