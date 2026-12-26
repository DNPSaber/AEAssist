using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.DarkKnight;

public sealed class P07_P6Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey TbnKey = new("the-blackest-night");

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
            .Note("[ST] P5-S/O 代码：＊能＊（西格玛）（Magical/Raidwide/Lethal） · 暗黑布道 · 错峰90s团减", "[ST] P5-S/O Run: ****mi* (Sigma Version) (Magical Raidwide / Lethal) - Dark Missionary - staggered 90s party mit")
            .UseCommand("mit.party.dark_missionary")
            .RetryUntilWindowEnd()
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);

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
            .Note("[MT] P5-S/O 超能脉冲（Magical/TankBuster/High） · 至黑之夜(MP>=3000)", "[MT] P5-S/O Hyper Pulse (Magical TankBuster / High) - The Blackest Night (MP>=3000)")
            .Poll(TryBlackestNight);

        plan.OnMechanic("p6_31602_1", TimelineAnchor.Impact, leadMs: 2200, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5-S/O 超能脉冲（Magical/TankBuster/High） · 至黑之夜(cotank) · 支援搭档坦克", "[ST] P5-S/O Hyper Pulse (Magical TankBuster / High) - The Blackest Night [target=cotank] - support co-tank")
            .UseCommand("mit.ally.blackest_night", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p6_33197_1", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5-S/O 太阳射线（Magical/TankBuster/Lethal） · 铁壁 · 首段承伤 · 可选行尸走肉", "[MT] P5-S/O Solar Ray (Magical TankBuster / Lethal) - Rampart - hit 1 - optional Living Dead")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_33197_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5-S/O 太阳射线（Magical/TankBuster/Lethal） · 奉献 · 首段承伤 · 可选行尸走肉", "[MT] P5-S/O Solar Ray (Magical TankBuster / Lethal) - Oblation - hit 1 - optional Living Dead")
            .UseCommand("mit.self.oblation")
            .RetryUntilWindowEnd()
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_33197_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5-S/O 太阳射线（Magical/TankBuster/Lethal） · 至黑之夜(MP>=3000) · 首段承伤 · 可选行尸走肉", "[MT] P5-S/O Solar Ray (Magical TankBuster / Lethal) - The Blackest Night (MP>=3000) - hit 1 - optional Living Dead")
            .Poll(TryBlackestNight);

        plan.OnMechanic("p6_33197_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5-S/O 太阳射线（Magical/TankBuster/Lethal） · 弃明投暗(仅魔法)", "[MT] P5-S/O Solar Ray (Magical TankBuster / Lethal) - Dark Mind (Magical only)")
            .UseCommand("mit.self.dark_mind")
            .RetryUntilWindowEnd()
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);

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
            .Note("[ST] P5-S/O 太阳射线（Magical/TankBuster/Lethal） · 铁壁 · 二段承伤 · 可选行尸走肉", "[ST] P5-S/O Solar Ray (Magical TankBuster / Lethal) - Rampart - hit 2 - optional Living Dead")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_31490_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5-S/O 太阳射线（Magical/TankBuster/Lethal） · 奉献 · 二段承伤 · 可选行尸走肉", "[ST] P5-S/O Solar Ray (Magical TankBuster / Lethal) - Oblation - hit 2 - optional Living Dead")
            .UseCommand("mit.self.oblation")
            .RetryUntilWindowEnd()
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_31490_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5-S/O 太阳射线（Magical/TankBuster/Lethal） · 至黑之夜(MP>=3000) · 二段承伤 · 可选行尸走肉", "[ST] P5-S/O Solar Ray (Magical TankBuster / Lethal) - The Blackest Night (MP>=3000) - hit 2 - optional Living Dead")
            .Poll(TryBlackestNight);

        plan.OnMechanic("p6_31490_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5-S/O 太阳射线（Magical/TankBuster/Lethal） · 弃明投暗(仅魔法)", "[ST] P5-S/O Solar Ray (Magical TankBuster / Lethal) - Dark Mind (Magical only)")
            .UseCommand("mit.self.dark_mind")
            .RetryUntilWindowEnd()
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_32789_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5-S/O 代码：＊能＊（欧米茄）（Magical/Raidwide/Lethal） · 雪仇 · 错峰雪仇", "[MT] P5-S/O Run: ****mi* (Omega Version) (Magical Raidwide / Lethal) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_32789_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5-S/O 代码：＊能＊（欧米茄）（Magical/Raidwide/Lethal） · 暗黑布道 · 错峰90s团减", "[MT] P5-S/O Run: ****mi* (Omega Version) (Magical Raidwide / Lethal) - Dark Missionary - staggered 90s party mit")
            .UseCommand("mit.party.dark_missionary")
            .RetryUntilWindowEnd()
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_33040_2", TimelineAnchor.Impact, leadMs: 2200, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5-S/O 你好，远处世界（Magical/TankBuster/High） · 奉献(cotank) · 支援搭档坦克", "[MT] P5-S/O Hello, Distant World (Magical TankBuster / High) - Oblation [target=cotank] - support co-tank")
            .UseCommand("mit.ally.oblation", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p6_33040_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5-S/O 你好，远处世界（Magical/TankBuster/High） · 至黑之夜(MP>=3000)", "[ST] P5-S/O Hello, Distant World (Magical TankBuster / High) - The Blackest Night (MP>=3000)")
            .Poll(TryBlackestNight);

        plan.OnMechanic("p6_33197_2", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5-S/O 太阳射线（Magical/TankBuster/Lethal） · 暗影墙(Lv100为暗影卫) · 首段承伤 · 可选行尸走肉", "[ST] P5-S/O Solar Ray (Magical TankBuster / Lethal) - Shadow Wall (Lv100: Shadowed Vigil) - hit 1 - optional Living Dead")
            .UseCommand("mit.self.shadow_wall")
            .RetryUntilWindowEnd()
            .Confirm("shadow-wall", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_33197_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5-S/O 太阳射线（Magical/TankBuster/Lethal） · 奉献 · 首段承伤 · 可选行尸走肉", "[ST] P5-S/O Solar Ray (Magical TankBuster / Lethal) - Oblation - hit 1 - optional Living Dead")
            .UseCommand("mit.self.oblation")
            .RetryUntilWindowEnd()
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_33197_2", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5-S/O 太阳射线（Magical/TankBuster/Lethal） · 至黑之夜(MP>=3000) · 首段承伤 · 可选行尸走肉", "[ST] P5-S/O Solar Ray (Magical TankBuster / Lethal) - The Blackest Night (MP>=3000) - hit 1 - optional Living Dead")
            .Poll(TryBlackestNight);

        plan.OnMechanic("p6_33197_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5-S/O 太阳射线（Magical/TankBuster/Lethal） · 弃明投暗(仅魔法)", "[ST] P5-S/O Solar Ray (Magical TankBuster / Lethal) - Dark Mind (Magical only)")
            .UseCommand("mit.self.dark_mind")
            .RetryUntilWindowEnd()
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);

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
            .Note("[MT] P5-S/O 太阳射线（Magical/TankBuster/Lethal） · 暗影墙(Lv100为暗影卫) · 二段承伤 · 可选行尸走肉", "[MT] P5-S/O Solar Ray (Magical TankBuster / Lethal) - Shadow Wall (Lv100: Shadowed Vigil) - hit 2 - optional Living Dead")
            .UseCommand("mit.self.shadow_wall")
            .RetryUntilWindowEnd()
            .Confirm("shadow-wall", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_31490_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5-S/O 太阳射线（Magical/TankBuster/Lethal） · 奉献 · 二段承伤 · 可选行尸走肉", "[MT] P5-S/O Solar Ray (Magical TankBuster / Lethal) - Oblation - hit 2 - optional Living Dead")
            .UseCommand("mit.self.oblation")
            .RetryUntilWindowEnd()
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_31490_2", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5-S/O 太阳射线（Magical/TankBuster/Lethal） · 至黑之夜(MP>=3000) · 二段承伤 · 可选行尸走肉", "[MT] P5-S/O Solar Ray (Magical TankBuster / Lethal) - The Blackest Night (MP>=3000) - hit 2 - optional Living Dead")
            .Poll(TryBlackestNight);

        plan.OnMechanic("p6_31490_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5-S/O 太阳射线（Magical/TankBuster/Lethal） · 弃明投暗(仅魔法)", "[MT] P5-S/O Solar Ray (Magical TankBuster / Lethal) - Dark Mind (Magical only)")
            .UseCommand("mit.self.dark_mind")
            .RetryUntilWindowEnd()
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_32626_1", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5-S/O 盲信（Magical/Raidwide/High） · 雪仇 · 错峰雪仇", "[ST] P5-S/O Blind Faith (Magical Raidwide / High) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_32626_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5-S/O 盲信（Magical/Raidwide/High） · 暗黑布道 · 错峰90s团减", "[ST] P5-S/O Blind Faith (Magical Raidwide / High) - Dark Missionary - staggered 90s party mit")
            .UseCommand("mit.party.dark_missionary")
            .RetryUntilWindowEnd()
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);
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
