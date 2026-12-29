using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Warrior;

public sealed class P08_P7Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p7");

        plan.HoldBurstWindow("p7", 29754, 84086);
        plan.AllowBurstWindow("p7", 84086, 99086);
        plan.AllowBurstWindow("p7", 143550, 151550);
        plan.AllowBurstWindow("p7", 204086, 219086);
        plan.AllowBurstWindow("p7", 263550, 271550);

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
            .Note("[ST] P7 死亡轮回剑（Magical/TankBuster/High）· 复仇(Lv90同步无Lv92强化) · 可选无敌单吃/防死", "[ST] P7 Akh Morn's Edge (Magical TankBuster / High) - Vengeance (no Lv92 Damnation trait synced Lv90) - optional invuln")
            .UseCommand("mit.self.vengeance")
            .RetryUntilWindowEnd()
            .Confirm("vengeance", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_28055_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P7 死亡轮回剑（Magical/TankBuster/High）· 原初的勇猛(COTANK) · 支援副T", "[MT] P7 Akh Morn's Edge (Magical TankBuster / High) - Nascent Flash [target=cotank] - support co-tank")
            .UseCommand("mit.ally.nascent_flash", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p7_28055_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P7 死亡轮回剑（Magical/TankBuster/High）· 原初的血气 · 可选无敌单吃/防死", "[ST] P7 Akh Morn's Edge (Magical TankBuster / High) - Bloodwhetting - optional invuln")
            .UseCommand("mit.self.bloodwhetting")
            .RetryUntilWindowEnd()
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);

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
            .Note("[ST] P7 十亿核爆剑（Magical/Raidwide/Lethal）· 摆脱 · 错峰90s团减", "[ST] P7 Gigaflare's Edge (Magical Raidwide / Lethal) - Shake It Off - staggered 90s party mit")
            .UseCommand("mit.party.shake_it_off")
            .RetryUntilWindowEnd()
            .Confirm("shake-it-off", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_28115_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P7 十亿核爆剑（Magical/Raidwide/Lethal）· 雪仇 · 错峰雪仇", "[ST] P7 Gigaflare's Edge (Magical Raidwide / Lethal) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_28063_5", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P7 三剑一体（Magical/TankBuster/High）· 原初的血气", "[MT] P7 Trinity (Magical TankBuster / High) - Bloodwhetting")
            .UseCommand("mit.self.bloodwhetting")
            .RetryUntilWindowEnd()
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);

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
            .Note("[ST] P7 死亡轮回剑（Magical/TankBuster/High）· 原初的勇猛(COTANK) · 支援主T", "[ST] P7 Akh Morn's Edge (Magical TankBuster / High) - Nascent Flash [target=cotank] - support co-tank")
            .UseCommand("mit.ally.nascent_flash", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p7_28055_2", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P7 死亡轮回剑（Magical/TankBuster/High）· 原初的血气 · 可选无敌单吃/防死", "[MT] P7 Akh Morn's Edge (Magical TankBuster / High) - Bloodwhetting - optional invuln")
            .UseCommand("mit.self.bloodwhetting")
            .RetryUntilWindowEnd()
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_28063_10", TimelineAnchor.Impact, leadMs: 2500, windowMs: 1500)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P7 三剑一体（Magical/TankBuster/High）· 挑衅 · 换T挑衅（provoke-only，受 tank_swap 控制）", "[ST] P7 Trinity (Magical TankBuster / High) - Provoke - tank swap Provoke (provoke-only; gated by tank_swap)")
            .Run(TrySwapProvoke);

        plan.OnMechanic("p7_28058_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P7 十亿核爆剑（Magical/Raidwide/Lethal）· 雪仇 · 错峰雪仇", "[MT] P7 Gigaflare's Edge (Magical Raidwide / Lethal) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_28058_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P7 十亿核爆剑（Magical/Raidwide/Lethal）· 摆脱 · 错峰90s团减", "[MT] P7 Gigaflare's Edge (Magical Raidwide / Lethal) - Shake It Off - staggered 90s party mit")
            .UseCommand("mit.party.shake_it_off")
            .RetryUntilWindowEnd()
            .Confirm("shake-it-off", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_28063_11", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P7 三剑一体（Magical/TankBuster/High）· 复仇(Lv90同步无Lv92强化)", "[ST] P7 Trinity (Magical TankBuster / High) - Vengeance (no Lv92 Damnation trait synced Lv90)")
            .UseCommand("mit.self.vengeance")
            .RetryUntilWindowEnd()
            .Confirm("vengeance", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_28063_11", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P7 三剑一体（Magical/TankBuster/High）· 原初的勇猛(COTANK) · 支援副T", "[MT] P7 Trinity (Magical TankBuster / High) - Nascent Flash [target=cotank] - support co-tank")
            .UseCommand("mit.ally.nascent_flash", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p7_28063_11", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P7 三剑一体（Magical/TankBuster/High）· 原初的血气", "[ST] P7 Trinity (Magical TankBuster / High) - Bloodwhetting")
            .UseCommand("mit.self.bloodwhetting")
            .RetryUntilWindowEnd()
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);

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
            .Note("[MT] P7 死亡轮回剑（Magical/TankBuster/Lethal）· 原初的勇猛(COTANK) · 支援副T", "[MT] P7 Akh Morn's Edge (Magical TankBuster / Lethal) - Nascent Flash [target=cotank] - support co-tank")
            .UseCommand("mit.ally.nascent_flash", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p7_28055_3", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P7 死亡轮回剑（Magical/TankBuster/Lethal）· 原初的血气 · 可选无敌单吃/防死", "[ST] P7 Akh Morn's Edge (Magical TankBuster / Lethal) - Bloodwhetting - optional invuln")
            .UseCommand("mit.self.bloodwhetting")
            .RetryUntilWindowEnd()
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);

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
