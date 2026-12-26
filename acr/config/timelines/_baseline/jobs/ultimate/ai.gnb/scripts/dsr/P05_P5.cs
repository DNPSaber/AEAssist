using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Gunbreaker;

public sealed class P05_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 82_362, 92_170);

        plan.OnMechanic("p5_25316_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5 纯洁心灵（Magical/Raidwide/Lethal）· 雪仇 · 错峰雪仇", "[MT] P5 Pure of Heart (Magical Raidwide / Lethal) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_25316_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5 纯洁心灵（Magical/Raidwide/Lethal）· 光之心 · 错峰90s团减", "[ST] P5 Pure of Heart (Magical Raidwide / Lethal) - Heart of Light - staggered 90s party mit")
            .UseCommand("mit.party.heart_of_light")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-light", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_27530_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5 螺旋枪（Magical/TankBuster/Lethal）· 石之心", "[MT] P5 Spiral Pierce (Magical TankBuster / Lethal) - Heart of Corundum")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_27530_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5 螺旋枪（Magical/TankBuster/Lethal）· 石之心", "[ST] P5 Spiral Pierce (Magical TankBuster / Lethal) - Heart of Corundum")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_25542_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5 古代爆震（Magical/Raidwide/Lethal）· 雪仇 · 错峰雪仇", "[ST] P5 Ancient Quaga (Magical Raidwide / Lethal) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_25543_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5 天踵（Physical/TankBuster/Lethal）· 星云(Lv90同步无Lv92强化) · 可选无敌单吃/防死", "[ST] P5 Heavenly Heel (Physical TankBuster / Lethal) - Nebula (no Lv92 Great Nebula trait synced Lv90) - optional invuln")
            .UseCommand("mit.self.nebula")
            .RetryUntilWindowEnd()
            .Confirm("nebula", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_25543_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5 天踵（Physical/TankBuster/Lethal）· 伪装", "[ST] P5 Heavenly Heel (Physical TankBuster / Lethal) - Camouflage")
            .UseCommand("mit.self.camouflage")
            .RetryUntilWindowEnd()
            .Confirm("camouflage", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_25543_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5 天踵（Physical/TankBuster/Lethal）· 石之心(COTANK) · 支援副T", "[MT] P5 Heavenly Heel (Physical TankBuster / Lethal) - Heart of Corundum [target=cotank] - support co-tank")
            .UseCommand("mit.ally.heart_of_corundum", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p5_25543_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5 天踵（Physical/TankBuster/Lethal）· 石之心 · 可选无敌单吃/防死", "[ST] P5 Heavenly Heel (Physical TankBuster / Lethal) - Heart of Corundum - optional invuln")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_25541_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5 阿斯卡隆之威（Physical/TankBuster/Lethal）· 星云(Lv90同步无Lv92强化)", "[MT] P5 Ascalon's Might (Physical TankBuster / Lethal) - Nebula (no Lv92 Great Nebula trait synced Lv90)")
            .UseCommand("mit.self.nebula")
            .RetryUntilWindowEnd()
            .Confirm("nebula", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_25541_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5 阿斯卡隆之威（Physical/TankBuster/Lethal）· 伪装", "[MT] P5 Ascalon's Might (Physical TankBuster / Lethal) - Camouflage")
            .UseCommand("mit.self.camouflage")
            .RetryUntilWindowEnd()
            .Confirm("camouflage", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_25541_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 1000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5 阿斯卡隆之威（Physical/TankBuster/Lethal）· 挑衅 · 换T挑衅（受 tank_swap 控制）", "[MT] P5 Ascalon's Might (Physical TankBuster / Lethal) - Provoke - tank swap Provoke (gated by tank_swap)")
            .Run(TrySwapProvoke);

        plan.OnMechanic("p5_25541_1", TimelineAnchor.Impact, leadMs: 500, windowMs: 1000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5 阿斯卡隆之威（Physical/TankBuster/Lethal）· 退避 · 换T退避（受 tank_swap 控制）", "[ST] P5 Ascalon's Might (Physical TankBuster / Lethal) - Shirk - tank swap Shirk (gated by tank_swap)")
            .Run(TrySwapShirk);

        plan.OnMechanic("p5_25542_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5 古代爆震（Magical/Raidwide/Lethal）· 光之心 · 错峰90s团减", "[MT] P5 Ancient Quaga (Magical Raidwide / Lethal) - Heart of Light - staggered 90s party mit")
            .UseCommand("mit.party.heart_of_light")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-light", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_25543_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5 天踵（Physical/TankBuster/High）· 铁壁 · 可选无敌单吃/防死", "[MT] P5 Heavenly Heel (Physical TankBuster / High) - Rampart - optional invuln")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_25543_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5 天踵（Physical/TankBuster/High）· 石之心(COTANK) · 支援主T", "[ST] P5 Heavenly Heel (Physical TankBuster / High) - Heart of Corundum [target=cotank] - support co-tank")
            .UseCommand("mit.ally.heart_of_corundum", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p5_25543_2", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5 天踵（Physical/TankBuster/High）· 石之心 · 可选无敌单吃/防死", "[MT] P5 Heavenly Heel (Physical TankBuster / High) - Heart of Corundum - optional invuln")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_25541_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5 阿斯卡隆之威（Physical/TankBuster/High）· 铁壁", "[ST] P5 Ascalon's Might (Physical TankBuster / High) - Rampart")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_25541_2", TimelineAnchor.Impact, leadMs: 1500, windowMs: 1000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5 阿斯卡隆之威（Physical/TankBuster/High）· 挑衅 · 换T挑衅（受 tank_swap 控制）", "[ST] P5 Ascalon's Might (Physical TankBuster / High) - Provoke - tank swap Provoke (gated by tank_swap)")
            .Run(TrySwapProvoke);

        plan.OnMechanic("p5_25541_2", TimelineAnchor.Impact, leadMs: 500, windowMs: 1000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5 阿斯卡隆之威（Physical/TankBuster/High）· 退避 · 换T退避（受 tank_swap 控制）", "[MT] P5 Ascalon's Might (Physical TankBuster / High) - Shirk - tank swap Shirk (gated by tank_swap)")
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
