using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Gunbreaker;

public sealed class P08_P7Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p7");

        plan.HoldBurstWindow("p7", 29_754, 84_086);
        plan.AllowBurstWindow("p7", 84_086, 99_086);
        plan.AllowBurstWindow("p7", 143_550, 151_550);
        plan.AllowBurstWindow("p7", 204_086, 219_086);
        plan.AllowBurstWindow("p7", 263_550, 271_550);

        plan.OnMechanic("p7_28063_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P7 三剑一体（Magical/TankBuster/High）· 铁壁", "[MT] P7 Trinity (Magical TankBuster / High) - Rampart")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_28063_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 1500)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P7 三剑一体（Magical/TankBuster/High）· 挑衅 · 换T挑衅（provoke-only，受 tank_swap 控制）", "[ST] P7 Trinity (Magical TankBuster / High) - Provoke - tank swap Provoke (provoke-only; gated by tank_swap)")
            .Run(TrySwapProvoke);

        plan.OnMechanic("p7_28055_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P7 死亡轮回剑（Magical/TankBuster/High）· 星云(Lv90同步无Lv92强化) · 可选无敌单吃/防死", "[ST] P7 Akh Morn's Edge (Magical TankBuster / High) - Nebula (no Lv92 Great Nebula trait synced Lv90) - optional invuln")
            .UseCommand("mit.self.nebula")
            .RetryUntilWindowEnd()
            .Confirm("nebula", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_28055_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P7 死亡轮回剑（Magical/TankBuster/High）· 石之心(COTANK) · 支援副T", "[MT] P7 Akh Morn's Edge (Magical TankBuster / High) - Heart of Corundum [target=cotank] - support co-tank")
            .UseCommand("mit.ally.heart_of_corundum", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p7_28055_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P7 死亡轮回剑（Magical/TankBuster/High）· 石之心 · 可选无敌单吃/防死", "[ST] P7 Akh Morn's Edge (Magical TankBuster / High) - Heart of Corundum - optional invuln")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_28063_4", TimelineAnchor.Impact, leadMs: 2500, windowMs: 1500)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P7 三剑一体（Magical/TankBuster/High）· 挑衅 · 换T挑衅（provoke-only，受 tank_swap 控制）", "[MT] P7 Trinity (Magical TankBuster / High) - Provoke - tank swap Provoke (provoke-only; gated by tank_swap)")
            .Run(TrySwapProvoke);

        plan.OnMechanic("p7_28058_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P7 十亿核爆剑（Magical/Raidwide/Lethal）· 雪仇 · 错峰雪仇", "[MT] P7 Gigaflare's Edge (Magical Raidwide / Lethal) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_28114_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P7 十亿核爆剑（Magical/Raidwide/Lethal）· 光之心 · 错峰90s团减", "[ST] P7 Gigaflare's Edge (Magical Raidwide / Lethal) - Heart of Light - staggered 90s party mit")
            .UseCommand("mit.party.heart_of_light")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-light", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_28115_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P7 十亿核爆剑（Magical/Raidwide/Lethal）· 雪仇 · 错峰雪仇", "[ST] P7 Gigaflare's Edge (Magical Raidwide / Lethal) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_28063_5", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P7 三剑一体（Magical/TankBuster/High）· 石之心", "[MT] P7 Trinity (Magical TankBuster / High) - Heart of Corundum")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_28063_6", TimelineAnchor.Impact, leadMs: 2500, windowMs: 1500)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P7 三剑一体（Magical/TankBuster/High）· 挑衅 · 换T挑衅（provoke-only，受 tank_swap 控制）", "[ST] P7 Trinity (Magical TankBuster / High) - Provoke - tank swap Provoke (provoke-only; gated by tank_swap)")
            .Run(TrySwapProvoke);

        plan.OnMechanic("p7_28063_8", TimelineAnchor.Impact, leadMs: 2500, windowMs: 1500)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P7 三剑一体（Magical/TankBuster/High）· 挑衅 · 换T挑衅（provoke-only，受 tank_swap 控制）", "[MT] P7 Trinity (Magical TankBuster / High) - Provoke - tank swap Provoke (provoke-only; gated by tank_swap)")
            .Run(TrySwapProvoke);

        plan.OnMechanic("p7_28055_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P7 死亡轮回剑（Magical/TankBuster/High）· 铁壁 · 可选无敌单吃/防死", "[MT] P7 Akh Morn's Edge (Magical TankBuster / High) - Rampart - optional invuln")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_28055_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P7 死亡轮回剑（Magical/TankBuster/High）· 石之心(COTANK) · 支援主T", "[ST] P7 Akh Morn's Edge (Magical TankBuster / High) - Heart of Corundum [target=cotank] - support co-tank")
            .UseCommand("mit.ally.heart_of_corundum", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p7_28055_2", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P7 死亡轮回剑（Magical/TankBuster/High）· 石之心 · 可选无敌单吃/防死", "[MT] P7 Akh Morn's Edge (Magical TankBuster / High) - Heart of Corundum - optional invuln")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_28065_9", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P7 三剑一体（Physical/TankBuster/High）· 伪装", "[MT] P7 Trinity (Physical TankBuster / High) - Camouflage")
            .UseCommand("mit.self.camouflage")
            .RetryUntilWindowEnd()
            .Confirm("camouflage", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_28063_10", TimelineAnchor.Impact, leadMs: 2500, windowMs: 1500)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P7 三剑一体（Magical/TankBuster/High）· 挑衅 · 换T挑衅（provoke-only，受 tank_swap 控制）", "[ST] P7 Trinity (Magical TankBuster / High) - Provoke - tank swap Provoke (provoke-only; gated by tank_swap)")
            .Run(TrySwapProvoke);

        plan.OnMechanic("p7_28058_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P7 十亿核爆剑（Magical/Raidwide/Lethal）· 光之心 · 错峰90s团减", "[MT] P7 Gigaflare's Edge (Magical Raidwide / Lethal) - Heart of Light - staggered 90s party mit")
            .UseCommand("mit.party.heart_of_light")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-light", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_28058_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P7 十亿核爆剑（Magical/Raidwide/Lethal）· 雪仇 · 错峰雪仇", "[MT] P7 Gigaflare's Edge (Magical Raidwide / Lethal) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_28063_11", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P7 三剑一体（Magical/TankBuster/High）· 星云(Lv90同步无Lv92强化)", "[ST] P7 Trinity (Magical TankBuster / High) - Nebula (no Lv92 Great Nebula trait synced Lv90)")
            .UseCommand("mit.self.nebula")
            .RetryUntilWindowEnd()
            .Confirm("nebula", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_28063_11", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P7 三剑一体（Magical/TankBuster/High）· 石之心(COTANK) · 支援副T", "[MT] P7 Trinity (Magical TankBuster / High) - Heart of Corundum [target=cotank] - support co-tank")
            .UseCommand("mit.ally.heart_of_corundum", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p7_28063_11", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P7 三剑一体（Magical/TankBuster/High）· 石之心", "[ST] P7 Trinity (Magical TankBuster / High) - Heart of Corundum")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_28063_12", TimelineAnchor.Impact, leadMs: 2500, windowMs: 1500)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P7 三剑一体（Magical/TankBuster/High）· 挑衅 · 换T挑衅（provoke-only，受 tank_swap 控制）", "[MT] P7 Trinity (Magical TankBuster / High) - Provoke - tank swap Provoke (provoke-only; gated by tank_swap)")
            .Run(TrySwapProvoke);

        plan.OnMechanic("p7_28063_14", TimelineAnchor.Impact, leadMs: 2500, windowMs: 1500)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P7 三剑一体（Magical/TankBuster/High）· 挑衅 · 换T挑衅（provoke-only，受 tank_swap 控制）", "[ST] P7 Trinity (Magical TankBuster / High) - Provoke - tank swap Provoke (provoke-only; gated by tank_swap)")
            .Run(TrySwapProvoke);

        plan.OnMechanic("p7_28055_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P7 死亡轮回剑（Magical/TankBuster/Lethal）· 铁壁 · 可选无敌单吃/防死", "[ST] P7 Akh Morn's Edge (Magical TankBuster / Lethal) - Rampart - optional invuln")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_28055_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P7 死亡轮回剑（Magical/TankBuster/Lethal）· 石之心(COTANK) · 支援副T", "[MT] P7 Akh Morn's Edge (Magical TankBuster / Lethal) - Heart of Corundum [target=cotank] - support co-tank")
            .UseCommand("mit.ally.heart_of_corundum", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p7_28055_3", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P7 死亡轮回剑（Magical/TankBuster/Lethal）· 石之心 · 可选无敌单吃/防死", "[ST] P7 Akh Morn's Edge (Magical TankBuster / Lethal) - Heart of Corundum - optional invuln")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_28063_16", TimelineAnchor.Impact, leadMs: 2500, windowMs: 1500)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P7 三剑一体（Magical/TankBuster/High）· 挑衅 · 换T挑衅（provoke-only，受 tank_swap 控制）", "[MT] P7 Trinity (Magical TankBuster / High) - Provoke - tank swap Provoke (provoke-only; gated by tank_swap)")
            .Run(TrySwapProvoke);
    }

    private static void TrySwapProvoke(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (!ctx.GetOptionEquals("tank_swap", "on"))
            return;
        ctx.InvokeCommand("util.provoke");
    }
}
