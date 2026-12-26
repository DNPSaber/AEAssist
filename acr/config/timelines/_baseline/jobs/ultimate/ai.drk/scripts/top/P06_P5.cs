using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.DarkKnight;

public sealed class P06_P5Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey TbnKey = new("the-blackest-night");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.DeclareOption("tank_swap", "自动换T (挑衅/退避)", "on", "on", "off");

        plan.AllowBurstWindow("p5", 19301, 24605);

        plan.OnMechanic("p5_33196_1", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5-D 太阳射线（Magical/TankBuster/Lethal） · 铁壁 · 首段承伤 · 可选行尸走肉", "[MT] P5-D Solar Ray (Magical TankBuster / Lethal) - Rampart - hit 1 - optional Living Dead")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_33196_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5-D 太阳射线（Magical/TankBuster/Lethal） · 奉献 · 首段承伤 · 可选行尸走肉", "[MT] P5-D Solar Ray (Magical TankBuster / Lethal) - Oblation - hit 1 - optional Living Dead")
            .UseCommand("mit.self.oblation")
            .RetryUntilWindowEnd()
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_33196_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5-D 太阳射线（Magical/TankBuster/Lethal） · 至黑之夜(MP>=3000) · 首段承伤 · 可选行尸走肉", "[MT] P5-D Solar Ray (Magical TankBuster / Lethal) - The Blackest Night (MP>=3000) - hit 1 - optional Living Dead")
            .Poll(TryBlackestNight);

        plan.OnMechanic("p5_33196_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5-D 太阳射线（Magical/TankBuster/Lethal） · 弃明投暗(仅魔法)", "[MT] P5-D Solar Ray (Magical TankBuster / Lethal) - Dark Mind (Magical only)")
            .UseCommand("mit.self.dark_mind")
            .RetryUntilWindowEnd()
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_31489_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 1500)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5-D 太阳射线（Magical/TankBuster/Lethal） · 换T挑衅(受 tank_swap 控制)", "[ST] P5-D Solar Ray (Magical TankBuster / Lethal) - tank swap Provoke (gated by tank_swap)")
            .Run(TrySwapProvoke);

        plan.OnMechanic("p5_31489_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 1500)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5-D 太阳射线（Magical/TankBuster/Lethal） · 换T退避(受 tank_swap 控制)", "[MT] P5-D Solar Ray (Magical TankBuster / Lethal) - tank swap Shirk (gated by tank_swap)")
            .Run(TrySwapShirk);

        plan.OnMechanic("p5_31489_1", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5-D 太阳射线（Magical/TankBuster/Lethal） · 铁壁 · 二段承伤 · 可选行尸走肉", "[ST] P5-D Solar Ray (Magical TankBuster / Lethal) - Rampart - hit 2 - optional Living Dead")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_31489_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5-D 太阳射线（Magical/TankBuster/Lethal） · 奉献 · 二段承伤 · 可选行尸走肉", "[ST] P5-D Solar Ray (Magical TankBuster / Lethal) - Oblation - hit 2 - optional Living Dead")
            .UseCommand("mit.self.oblation")
            .RetryUntilWindowEnd()
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_31489_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5-D 太阳射线（Magical/TankBuster/Lethal） · 至黑之夜(MP>=3000) · 二段承伤 · 可选行尸走肉", "[ST] P5-D Solar Ray (Magical TankBuster / Lethal) - The Blackest Night (MP>=3000) - hit 2 - optional Living Dead")
            .Poll(TryBlackestNight);

        plan.OnMechanic("p5_31489_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5-D 太阳射线（Magical/TankBuster/Lethal） · 弃明投暗(仅魔法)", "[ST] P5-D Solar Ray (Magical TankBuster / Lethal) - Dark Mind (Magical only)")
            .UseCommand("mit.self.dark_mind")
            .RetryUntilWindowEnd()
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_31624_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5-D 代码：＊能＊（德尔塔）（Magical/Raidwide/Lethal） · 暗黑布道 · 错峰90s团减", "[MT] P5-D Run: ****mi* (Delta Version) (Magical Raidwide / Lethal) - Dark Missionary - staggered 90s party mit")
            .UseCommand("mit.party.dark_missionary")
            .RetryUntilWindowEnd()
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_31624_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5-D 代码：＊能＊（德尔塔）（Magical/Raidwide/Lethal） · 雪仇 · 错峰雪仇", "[ST] P5-D Run: ****mi* (Delta Version) (Magical Raidwide / Lethal) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_31528_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5-D 盾连击S（Physical/TankBuster/Medium） · 至黑之夜(MP>=3000)", "[MT] P5-D Beyond Defense (Physical TankBuster / Medium) - The Blackest Night (MP>=3000)")
            .Poll(TryBlackestNight);

        plan.OnMechanic("p5_31528_1", TimelineAnchor.Impact, leadMs: 2200, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5-D 盾连击S（Physical/TankBuster/Medium） · 奉献(cotank) · 支援搭档坦克", "[ST] P5-D Beyond Defense (Physical TankBuster / Medium) - Oblation [target=cotank] - support co-tank")
            .UseCommand("mit.ally.oblation", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p5_33196_2", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5-D 太阳射线（Magical/TankBuster/Lethal） · 暗影墙(Lv100为暗影卫) · 首段承伤 · 可选行尸走肉", "[ST] P5-D Solar Ray (Magical TankBuster / Lethal) - Shadow Wall (Lv100: Shadowed Vigil) - hit 1 - optional Living Dead")
            .UseCommand("mit.self.shadow_wall")
            .RetryUntilWindowEnd()
            .Confirm("shadow-wall", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_33196_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5-D 太阳射线（Magical/TankBuster/Lethal） · 奉献 · 首段承伤 · 可选行尸走肉", "[ST] P5-D Solar Ray (Magical TankBuster / Lethal) - Oblation - hit 1 - optional Living Dead")
            .UseCommand("mit.self.oblation")
            .RetryUntilWindowEnd()
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_33196_2", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5-D 太阳射线（Magical/TankBuster/Lethal） · 至黑之夜(MP>=3000) · 首段承伤 · 可选行尸走肉", "[ST] P5-D Solar Ray (Magical TankBuster / Lethal) - The Blackest Night (MP>=3000) - hit 1 - optional Living Dead")
            .Poll(TryBlackestNight);

        plan.OnMechanic("p5_33196_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5-D 太阳射线（Magical/TankBuster/Lethal） · 弃明投暗(仅魔法)", "[ST] P5-D Solar Ray (Magical TankBuster / Lethal) - Dark Mind (Magical only)")
            .UseCommand("mit.self.dark_mind")
            .RetryUntilWindowEnd()
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_31489_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 1500)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5-D 太阳射线（Magical/TankBuster/Lethal） · 换T挑衅(受 tank_swap 控制)", "[MT] P5-D Solar Ray (Magical TankBuster / Lethal) - tank swap Provoke (gated by tank_swap)")
            .Run(TrySwapProvoke);

        plan.OnMechanic("p5_31489_2", TimelineAnchor.Impact, leadMs: 1500, windowMs: 1500)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5-D 太阳射线（Magical/TankBuster/Lethal） · 换T退避(受 tank_swap 控制)", "[ST] P5-D Solar Ray (Magical TankBuster / Lethal) - tank swap Shirk (gated by tank_swap)")
            .Run(TrySwapShirk);

        plan.OnMechanic("p5_31489_2", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5-D 太阳射线（Magical/TankBuster/Lethal） · 暗影墙(Lv100为暗影卫) · 二段承伤 · 可选行尸走肉", "[MT] P5-D Solar Ray (Magical TankBuster / Lethal) - Shadow Wall (Lv100: Shadowed Vigil) - hit 2 - optional Living Dead")
            .UseCommand("mit.self.shadow_wall")
            .RetryUntilWindowEnd()
            .Confirm("shadow-wall", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_31489_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5-D 太阳射线（Magical/TankBuster/Lethal） · 奉献 · 二段承伤 · 可选行尸走肉", "[MT] P5-D Solar Ray (Magical TankBuster / Lethal) - Oblation - hit 2 - optional Living Dead")
            .UseCommand("mit.self.oblation")
            .RetryUntilWindowEnd()
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_31489_2", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5-D 太阳射线（Magical/TankBuster/Lethal） · 至黑之夜(MP>=3000) · 二段承伤 · 可选行尸走肉", "[MT] P5-D Solar Ray (Magical TankBuster / Lethal) - The Blackest Night (MP>=3000) - hit 2 - optional Living Dead")
            .Poll(TryBlackestNight);

        plan.OnMechanic("p5_31489_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5-D 太阳射线（Magical/TankBuster/Lethal） · 弃明投暗(仅魔法)", "[MT] P5-D Solar Ray (Magical TankBuster / Lethal) - Dark Mind (Magical only)")
            .UseCommand("mit.self.dark_mind")
            .RetryUntilWindowEnd()
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);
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
