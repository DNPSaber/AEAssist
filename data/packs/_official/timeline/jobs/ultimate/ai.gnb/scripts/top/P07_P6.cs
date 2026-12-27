using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Gunbreaker;

public sealed class P07_P6Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p6");

        plan.AllowBurstWindow("p6", 160_381, 175_381);
        plan.HoldBurstWindow("p6", 241_126, 245_884);

        plan.OnMechanic("p6_32788_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5-S/O 代码：＊能＊（西格玛）（Magical/Raidwide/Lethal） · 雪仇 · 错峰雪仇", "[MT] P5-S/O Run: ****mi* (Sigma Version) (Magical Raidwide / Lethal) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_32788_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5-S/O 代码：＊能＊（西格玛）（Magical/Raidwide/Lethal） · 光之心 · 错峰90s团减", "[ST] P5-S/O Run: ****mi* (Sigma Version) (Magical Raidwide / Lethal) - Heart of Light - staggered 90s party mit")
            .UseCommand("mit.party.heart_of_light")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-light", timeoutMs: 4000, phaseBound: true);

        plan.AtPhaseTime("p6", 33393, windowMs: 1500)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5-S 能量放出 · 防击退踩塔", "[MT] P5 Sigma Discharger - Anti-KB for towers")
            .UseCommand("util.anti_kb");

        plan.AtPhaseTime("p6", 33393, windowMs: 1500)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5-S 能量放出 · 防击退踩塔", "[ST] P5 Sigma Discharger - Anti-KB for towers")
            .UseCommand("util.anti_kb");

        plan.OnMechanic("p6_31602_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5-S/O 超能脉冲（Magical/TankBuster/High） · 刚玉之心", "[MT] P5-S/O Hyper Pulse (Magical TankBuster / High) - Heart of Corundum")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_31602_1", TimelineAnchor.Impact, leadMs: 2200, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5-S/O 超能脉冲（Magical/TankBuster/High） · 刚玉之心(cotank) · 支援搭档坦克", "[ST] P5-S/O Hyper Pulse (Magical TankBuster / High) - Heart of Corundum [target=cotank] - support co-tank")
            .UseCommand("mit.ally.heart_of_corundum", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p6_33197_1", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5-S/O 太阳射线（Magical/TankBuster/Lethal） · 铁壁 · 首段承伤 · 可选超火流星", "[MT] P5-S/O Solar Ray (Magical TankBuster / Lethal) - Rampart - hit 1 - optional Superbolide")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_33197_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5-S/O 太阳射线（Magical/TankBuster/Lethal） · 刚玉之心 · 首段承伤 · 可选超火流星", "[MT] P5-S/O Solar Ray (Magical TankBuster / Lethal) - Heart of Corundum - hit 1 - optional Superbolide")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_31490_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 1500)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5-S/O 太阳射线（Magical/TankBuster/Lethal） · 换T挑衅(受 tank_swap 控制)", "[ST] P5-S/O Solar Ray (Magical TankBuster / Lethal) - tank swap Provoke (gated by tank_swap)")
            .Run(TrySwapProvoke);

        plan.OnMechanic("p6_31490_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 1500)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5-S/O 太阳射线（Magical/TankBuster/Lethal） · 换T退避(受 tank_swap 控制)", "[MT] P5-S/O Solar Ray (Magical TankBuster / Lethal) - tank swap Shirk (gated by tank_swap)")
            .Run(TrySwapShirk);

        plan.OnMechanic("p6_31490_1", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5-S/O 太阳射线（Magical/TankBuster/Lethal） · 铁壁 · 二段承伤 · 可选超火流星", "[ST] P5-S/O Solar Ray (Magical TankBuster / Lethal) - Rampart - hit 2 - optional Superbolide")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_31490_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5-S/O 太阳射线（Magical/TankBuster/Lethal） · 刚玉之心 · 二段承伤 · 可选超火流星", "[ST] P5-S/O Solar Ray (Magical TankBuster / Lethal) - Heart of Corundum - hit 2 - optional Superbolide")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_32789_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5-S/O 代码：＊能＊（欧米茄）（Magical/Raidwide/Lethal） · 雪仇 · 错峰雪仇", "[MT] P5-S/O Run: ****mi* (Omega Version) (Magical Raidwide / Lethal) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_32789_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5-S/O 代码：＊能＊（欧米茄）（Magical/Raidwide/Lethal） · 光之心 · 错峰90s团减", "[MT] P5-S/O Run: ****mi* (Omega Version) (Magical Raidwide / Lethal) - Heart of Light - staggered 90s party mit")
            .UseCommand("mit.party.heart_of_light")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-light", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_33040_2", TimelineAnchor.Impact, leadMs: 2200, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5-S/O 你好，远处世界（Magical/TankBuster/High） · 刚玉之心(cotank) · 支援搭档坦克", "[MT] P5-S/O Hello, Distant World (Magical TankBuster / High) - Heart of Corundum [target=cotank] - support co-tank")
            .UseCommand("mit.ally.heart_of_corundum", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p6_33040_2", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5-S/O 你好，远处世界（Magical/TankBuster/High） · 极光", "[ST] P5-S/O Hello, Distant World (Magical TankBuster / High) - Aurora")
            .UseCommand("mit.self.aurora")
            .RetryUntilWindowEnd()
            .Confirm("aurora", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_33197_2", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5-S/O 太阳射线（Magical/TankBuster/Lethal） · 星云(Lv100为大星云) · 首段承伤 · 可选超火流星", "[ST] P5-S/O Solar Ray (Magical TankBuster / Lethal) - Nebula (Lv100: Great Nebula) - hit 1 - optional Superbolide")
            .UseCommand("mit.self.nebula")
            .RetryUntilWindowEnd()
            .Confirm("nebula", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_33197_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5-S/O 太阳射线（Magical/TankBuster/Lethal） · 刚玉之心 · 首段承伤 · 可选超火流星", "[ST] P5-S/O Solar Ray (Magical TankBuster / Lethal) - Heart of Corundum - hit 1 - optional Superbolide")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_31490_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 1500)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5-S/O 太阳射线（Magical/TankBuster/Lethal） · 换T挑衅(受 tank_swap 控制)", "[MT] P5-S/O Solar Ray (Magical TankBuster / Lethal) - tank swap Provoke (gated by tank_swap)")
            .Run(TrySwapProvoke);

        plan.OnMechanic("p6_31490_2", TimelineAnchor.Impact, leadMs: 1500, windowMs: 1500)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5-S/O 太阳射线（Magical/TankBuster/Lethal） · 换T退避(受 tank_swap 控制)", "[ST] P5-S/O Solar Ray (Magical TankBuster / Lethal) - tank swap Shirk (gated by tank_swap)")
            .Run(TrySwapShirk);

        plan.OnMechanic("p6_31490_2", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5-S/O 太阳射线（Magical/TankBuster/Lethal） · 星云(Lv100为大星云) · 二段承伤 · 可选超火流星", "[MT] P5-S/O Solar Ray (Magical TankBuster / Lethal) - Nebula (Lv100: Great Nebula) - hit 2 - optional Superbolide")
            .UseCommand("mit.self.nebula")
            .RetryUntilWindowEnd()
            .Confirm("nebula", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_31490_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5-S/O 太阳射线（Magical/TankBuster/Lethal） · 刚玉之心 · 二段承伤 · 可选超火流星", "[MT] P5-S/O Solar Ray (Magical TankBuster / Lethal) - Heart of Corundum - hit 2 - optional Superbolide")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_32626_1", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5-S/O 盲信（Magical/Raidwide/High） · 雪仇 · 错峰雪仇", "[ST] P5-S/O Blind Faith (Magical Raidwide / High) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_32626_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5-S/O 盲信（Magical/Raidwide/High） · 光之心 · 错峰90s团减", "[ST] P5-S/O Blind Faith (Magical Raidwide / High) - Heart of Light - staggered 90s party mit")
            .UseCommand("mit.party.heart_of_light")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-light", timeoutMs: 4000, phaseBound: true);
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
