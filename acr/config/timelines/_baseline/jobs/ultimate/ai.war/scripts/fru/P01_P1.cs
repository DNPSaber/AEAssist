using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Fru.Warrior;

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
            .Note("[MT] P1 连锁爆印铭刻（Magical/TankBuster/Lethal）· 原初的血气 · 可选无敌处理", "[MT] P1 Powder Mark Trail (Magical TankBuster / Lethal) - Bloodwhetting - optional invuln")
            .UseCommand("mit.self.bloodwhetting")
            .RetryUntilWindowEnd()
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);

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

        plan.OnMechanic("p1_40168_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P1 连锁爆印铭刻（Magical/TankBuster/Lethal）· 原初的勇猛(COTANK) · 支援主T", "[ST] P1 Powder Mark Trail (Magical TankBuster / Lethal) - Nascent Flash [target=cotank] - support MT")
            .UseCommand("mit.ally.nascent_flash", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_40169_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1 爆印（Magical/TankBuster/Lethal）· 戮罪", "[MT] P1 Burn Mark (Magical TankBuster / Lethal) - Damnation")
            .UseCommand("mit.self.vengeance")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_40169_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P1 爆印（Magical/TankBuster/Lethal）· 戮罪", "[ST] P1 Burn Mark (Magical TankBuster / Lethal) - Damnation")
            .UseCommand("mit.self.vengeance")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_40170_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1 光焰圆光（Magical/Raidwide/Lethal）· 雪仇 · 错峰雪仇", "[MT] P1 Burnished Glory (Magical Raidwide / Lethal) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_40170_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1 光焰圆光（Magical/Raidwide/Lethal）· 摆脱 · 错峰90s团减", "[MT] P1 Burnished Glory (Magical Raidwide / Lethal) - Shake It Off - staggered 90s party mit")
            .UseCommand("mit.party.shake_it_off")
            .RetryUntilWindowEnd()
            .Confirm("shake-it-off", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_40142_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P1 罪雷（Magical/TankBuster/High）· 战栗", "[ST] P1 Sinsmite (Magical TankBuster / High) - Thrill of Battle")
            .UseCommand("mit.self.thrill")
            .RetryUntilWindowEnd()
            .Confirm("thrill-of-battle", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_40170_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P1 光焰圆光（Magical/Raidwide/Lethal）· 雪仇 · 错峰雪仇", "[ST] P1 Burnished Glory (Magical Raidwide / Lethal) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_40170_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P1 光焰圆光（Magical/Raidwide/Lethal）· 摆脱 · 错峰90s团减", "[ST] P1 Burnished Glory (Magical Raidwide / Lethal) - Shake It Off - staggered 90s party mit")
            .UseCommand("mit.party.shake_it_off")
            .RetryUntilWindowEnd()
            .Confirm("shake-it-off", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_40168_2", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1 连锁爆印铭刻（Magical/TankBuster/Lethal）· 挑衅 · 换T挑衅（shirkOptional，无敌轴可关 tank_swap）", "[MT] P1 Powder Mark Trail (Magical TankBuster / Lethal) - Provoke - tank swap Provoke (shirkOptional; set tank_swap=off for invuln)")
            .Run(TrySwapProvoke);

        plan.OnMechanic("p1_40168_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1 连锁爆印铭刻（Magical/TankBuster/Lethal）· 原初的勇猛(COTANK) · 支援副T", "[MT] P1 Powder Mark Trail (Magical TankBuster / Lethal) - Nascent Flash [target=cotank] - support ST")
            .UseCommand("mit.ally.nascent_flash", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_40168_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P1 连锁爆印铭刻（Magical/TankBuster/Lethal）· 原初的血气 · 可选无敌处理", "[ST] P1 Powder Mark Trail (Magical TankBuster / Lethal) - Bloodwhetting - optional invuln")
            .UseCommand("mit.self.bloodwhetting")
            .RetryUntilWindowEnd()
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);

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
