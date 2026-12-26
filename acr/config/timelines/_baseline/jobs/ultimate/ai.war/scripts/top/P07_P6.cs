using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Warrior;

public sealed class P07_P6Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p6");

        plan.AllowBurstWindow("p6", 160381, 175381);
        plan.HoldBurstWindow("p6", 241126, 245884);

        plan.OnMechanic("p6_32788_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5-S/O 代码：＊能＊（西格玛）（Magical/Raidwide/Lethal） · 雪仇 · 错峰雪仇", "[MT] P5-S/O Run: ****mi* (Sigma Version) (Magical Raidwide / Lethal) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_32788_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5-S/O 代码：＊能＊（西格玛）（Magical/Raidwide/Lethal） · 摆脱 · 错峰90s团减", "[ST] P5-S/O Run: ****mi* (Sigma Version) (Magical Raidwide / Lethal) - Shake It Off - staggered 90s party mit")
            .UseCommand("mit.party.shake_it_off")
            .RetryUntilWindowEnd()
            .Confirm("shake-it-off", timeoutMs: 4000, phaseBound: true);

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
            .Note("[MT] P5-S/O 超能脉冲（Magical/TankBuster/High） · 原初的血气", "[MT] P5-S/O Hyper Pulse (Magical TankBuster / High) - Bloodwhetting")
            .UseCommand("mit.self.bloodwhetting")
            .RetryUntilWindowEnd()
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_31602_1", TimelineAnchor.Impact, leadMs: 2200, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5-S/O 超能脉冲（Magical/TankBuster/High） · 原初的勇猛(cotank) · 支援搭档坦克", "[ST] P5-S/O Hyper Pulse (Magical TankBuster / High) - Nascent Flash [target=cotank] - support co-tank")
            .UseCommand("mit.ally.nascent_flash", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p6_33197_1", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5-S/O 太阳射线（Magical/TankBuster/Lethal） · 铁壁 · 首段承伤 · 可选死斗", "[MT] P5-S/O Solar Ray (Magical TankBuster / Lethal) - Rampart - hit 1 - optional Holmgang")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_33197_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5-S/O 太阳射线（Magical/TankBuster/Lethal） · 原初的血气 · 首段承伤 · 可选死斗", "[MT] P5-S/O Solar Ray (Magical TankBuster / Lethal) - Bloodwhetting - hit 1 - optional Holmgang")
            .UseCommand("mit.self.bloodwhetting")
            .RetryUntilWindowEnd()
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);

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
            .Note("[ST] P5-S/O 太阳射线（Magical/TankBuster/Lethal） · 铁壁 · 二段承伤 · 可选死斗", "[ST] P5-S/O Solar Ray (Magical TankBuster / Lethal) - Rampart - hit 2 - optional Holmgang")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_31490_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5-S/O 太阳射线（Magical/TankBuster/Lethal） · 原初的血气 · 二段承伤 · 可选死斗", "[ST] P5-S/O Solar Ray (Magical TankBuster / Lethal) - Bloodwhetting - hit 2 - optional Holmgang")
            .UseCommand("mit.self.bloodwhetting")
            .RetryUntilWindowEnd()
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_32789_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5-S/O 代码：＊能＊（欧米茄）（Magical/Raidwide/Lethal） · 雪仇 · 错峰雪仇", "[MT] P5-S/O Run: ****mi* (Omega Version) (Magical Raidwide / Lethal) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_32789_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5-S/O 代码：＊能＊（欧米茄）（Magical/Raidwide/Lethal） · 摆脱 · 错峰90s团减", "[MT] P5-S/O Run: ****mi* (Omega Version) (Magical Raidwide / Lethal) - Shake It Off - staggered 90s party mit")
            .UseCommand("mit.party.shake_it_off")
            .RetryUntilWindowEnd()
            .Confirm("shake-it-off", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_33040_2", TimelineAnchor.Impact, leadMs: 2200, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5-S/O 你好，远处世界（Magical/TankBuster/High） · 原初的勇猛(cotank) · 支援搭档坦克", "[MT] P5-S/O Hello, Distant World (Magical TankBuster / High) - Nascent Flash [target=cotank] - support co-tank")
            .UseCommand("mit.ally.nascent_flash", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p6_33040_2", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5-S/O 你好，远处世界（Magical/TankBuster/High） · 战栗", "[ST] P5-S/O Hello, Distant World (Magical TankBuster / High) - Thrill of Battle")
            .UseCommand("mit.self.thrill")
            .RetryUntilWindowEnd()
            .Confirm("thrill-of-battle", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_33197_2", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5-S/O 太阳射线（Magical/TankBuster/Lethal） · 复仇(Lv100为戮罪) · 首段承伤 · 可选死斗", "[ST] P5-S/O Solar Ray (Magical TankBuster / Lethal) - Vengeance (Lv100: Damnation) - hit 1 - optional Holmgang")
            .UseCommand("mit.self.vengeance")
            .RetryUntilWindowEnd()
            .Confirm("vengeance", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_33197_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5-S/O 太阳射线（Magical/TankBuster/Lethal） · 原初的血气 · 首段承伤 · 可选死斗", "[ST] P5-S/O Solar Ray (Magical TankBuster / Lethal) - Bloodwhetting - hit 1 - optional Holmgang")
            .UseCommand("mit.self.bloodwhetting")
            .RetryUntilWindowEnd()
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);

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
            .Note("[MT] P5-S/O 太阳射线（Magical/TankBuster/Lethal） · 复仇(Lv100为戮罪) · 二段承伤 · 可选死斗", "[MT] P5-S/O Solar Ray (Magical TankBuster / Lethal) - Vengeance (Lv100: Damnation) - hit 2 - optional Holmgang")
            .UseCommand("mit.self.vengeance")
            .RetryUntilWindowEnd()
            .Confirm("vengeance", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_31490_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5-S/O 太阳射线（Magical/TankBuster/Lethal） · 原初的血气 · 二段承伤 · 可选死斗", "[MT] P5-S/O Solar Ray (Magical TankBuster / Lethal) - Bloodwhetting - hit 2 - optional Holmgang")
            .UseCommand("mit.self.bloodwhetting")
            .RetryUntilWindowEnd()
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_32626_1", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5-S/O 盲信（Magical/Raidwide/High） · 雪仇 · 错峰雪仇", "[ST] P5-S/O Blind Faith (Magical Raidwide / High) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_32626_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5-S/O 盲信（Magical/Raidwide/High） · 摆脱 · 错峰90s团减", "[ST] P5-S/O Blind Faith (Magical Raidwide / High) - Shake It Off - staggered 90s party mit")
            .UseCommand("mit.party.shake_it_off")
            .RetryUntilWindowEnd()
            .Confirm("shake-it-off", timeoutMs: 4000, phaseBound: true);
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
