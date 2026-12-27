using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Fru.DarkKnight;

public sealed class P01_P1Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey TbnKey = new("the-blackest-night");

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

        plan.OnMechanic("p1_40168_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1 连锁爆印铭刻（Magical/TankBuster/Lethal）· 奉献", "[MT] P1 Powder Mark Trail (Magical TankBuster / Lethal) - Oblation")
            .UseCommand("mit.self.oblation")
            .RetryUntilWindowEnd()
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_40168_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1 连锁爆印铭刻（Magical/TankBuster/Lethal）· 至黑之夜 · 魔力充足时叠加黑盾", "[MT] P1 Powder Mark Trail (Magical TankBuster / Lethal) - The Blackest Night - poll until MP ready")
            .Poll(TryBlackestNight);

        plan.OnMechanic("p1_40168_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1 连锁爆印铭刻（Magical/TankBuster/Lethal）· 弃明投暗", "[MT] P1 Powder Mark Trail (Magical TankBuster / Lethal) - Dark Mind")
            .UseCommand("mit.self.dark_mind")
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
            .Note("[ST] P1 连锁爆印铭刻（Magical/TankBuster/Lethal）· 奉献(COTANK) · 支援主T", "[ST] P1 Powder Mark Trail (Magical TankBuster / Lethal) - Oblation [target=cotank] - support MT")
            .UseCommand("mit.ally.oblation", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_40168_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P1 连锁爆印铭刻（Magical/TankBuster/Lethal）· 至黑之夜(COTANK) · 支援主T黑盾", "[ST] P1 Powder Mark Trail (Magical TankBuster / Lethal) - The Blackest Night [target=cotank] - support MT")
            .UseCommand("mit.ally.blackest_night", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_40168_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P1 连锁爆印铭刻（Magical/TankBuster/Lethal）· 弃明投暗", "[ST] P1 Powder Mark Trail (Magical TankBuster / Lethal) - Dark Mind")
            .UseCommand("mit.self.dark_mind")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_40169_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1 爆印（Magical/TankBuster/Lethal）· 暗影卫", "[MT] P1 Burn Mark (Magical TankBuster / Lethal) - Shadowed Vigil")
            .UseCommand("mit.self.shadow_wall")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_40169_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1 爆印（Magical/TankBuster/Lethal）· 至黑之夜 · 魔力充足时叠加黑盾", "[MT] P1 Burn Mark (Magical TankBuster / Lethal) - The Blackest Night - poll until MP ready")
            .Poll(TryBlackestNight);

        plan.OnMechanic("p1_40169_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P1 爆印（Magical/TankBuster/Lethal）· 暗影卫", "[ST] P1 Burn Mark (Magical TankBuster / Lethal) - Shadowed Vigil")
            .UseCommand("mit.self.shadow_wall")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_40170_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1 光焰圆光（Magical/Raidwide/Lethal）· 暗黑布道 · 错峰90s魔减", "[MT] P1 Burnished Glory (Magical Raidwide / Lethal) - Dark Missionary - staggered 90s magic party mit")
            .UseCommand("mit.party.dark_missionary")
            .RetryUntilWindowEnd()
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_40170_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1 光焰圆光（Magical/Raidwide/Lethal）· 雪仇 · 错峰雪仇", "[MT] P1 Burnished Glory (Magical Raidwide / Lethal) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_40142_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1 罪雷（Magical/TankBuster/High）· 至黑之夜 · 魔力充足时叠加黑盾", "[MT] P1 Sinsmite (Magical TankBuster / High) - The Blackest Night - poll until MP ready")
            .Poll(TryBlackestNight);

        plan.OnMechanic("p1_40170_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P1 光焰圆光（Magical/Raidwide/Lethal）· 暗黑布道 · 错峰90s魔减", "[ST] P1 Burnished Glory (Magical Raidwide / Lethal) - Dark Missionary - staggered 90s magic party mit")
            .UseCommand("mit.party.dark_missionary")
            .RetryUntilWindowEnd()
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);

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

        plan.OnMechanic("p1_40168_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1 连锁爆印铭刻（Magical/TankBuster/Lethal）· 奉献", "[MT] P1 Powder Mark Trail (Magical TankBuster / Lethal) - Oblation")
            .UseCommand("mit.self.oblation")
            .RetryUntilWindowEnd()
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_40168_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1 连锁爆印铭刻（Magical/TankBuster/Lethal）· 至黑之夜 · 魔力充足时叠加黑盾", "[MT] P1 Powder Mark Trail (Magical TankBuster / Lethal) - The Blackest Night - poll until MP ready")
            .Poll(TryBlackestNight);

        plan.OnMechanic("p1_40168_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1 连锁爆印铭刻（Magical/TankBuster/Lethal）· 弃明投暗", "[MT] P1 Powder Mark Trail (Magical TankBuster / Lethal) - Dark Mind")
            .UseCommand("mit.self.dark_mind")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_40168_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P1 连锁爆印铭刻（Magical/TankBuster/Lethal）· 奉献(COTANK) · 支援主T", "[ST] P1 Powder Mark Trail (Magical TankBuster / Lethal) - Oblation [target=cotank] - support MT")
            .UseCommand("mit.ally.oblation", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_40168_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P1 连锁爆印铭刻（Magical/TankBuster/Lethal）· 至黑之夜(COTANK) · 支援主T黑盾", "[ST] P1 Powder Mark Trail (Magical TankBuster / Lethal) - The Blackest Night [target=cotank] - support MT")
            .UseCommand("mit.ally.blackest_night", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_40168_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P1 连锁爆印铭刻（Magical/TankBuster/Lethal）· 弃明投暗", "[ST] P1 Powder Mark Trail (Magical TankBuster / Lethal) - Dark Mind")
            .UseCommand("mit.self.dark_mind")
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

    private static bool TryBlackestNight(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.Player.CurrentMp < 3000 || !FrameQuery.ActionReady(in frame, TbnKey))
            return false;

        ctx.InvokeCommand("mit.self.blackest_night");
        return true;
    }
}
