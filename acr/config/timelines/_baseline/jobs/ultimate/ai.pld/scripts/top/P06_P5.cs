using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Paladin;

public sealed class P06_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.DeclareOption("tank_swap", "自动换T (挑衅/退避)", "on", "on", "off");

        plan.AllowBurstWindow("p5", 19301, 24605);

        plan.OnMechanic("p5_33196_1", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5-D 太阳射线（Magical/TankBuster/Lethal） · 铁壁 · 首段承伤 · 可选神圣领域", "[MT] P5-D Solar Ray (Magical TankBuster / Lethal) - Rampart - hit 1 - optional Hallowed Ground")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_33196_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5-D 太阳射线（Magical/TankBuster/Lethal） · 圣盾阵 · 首段承伤 · 可选神圣领域", "[MT] P5-D Solar Ray (Magical TankBuster / Lethal) - Holy Sheltron - hit 1 - optional Hallowed Ground")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();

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
            .Note("[ST] P5-D 太阳射线（Magical/TankBuster/Lethal） · 铁壁 · 二段承伤 · 可选神圣领域", "[ST] P5-D Solar Ray (Magical TankBuster / Lethal) - Rampart - hit 2 - optional Hallowed Ground")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_31489_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5-D 太阳射线（Magical/TankBuster/Lethal） · 圣盾阵 · 二段承伤 · 可选神圣领域", "[ST] P5-D Solar Ray (Magical TankBuster / Lethal) - Holy Sheltron - hit 2 - optional Hallowed Ground")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p5_31624_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5-D 代码：＊能＊（德尔塔）（Magical/Raidwide/Lethal） · 圣光幕帘 · 错峰90s团减", "[MT] P5-D Run: ****mi* (Delta Version) (Magical Raidwide / Lethal) - Divine Veil - staggered 90s party mit")
            .UseCommand("mit.party.divine_veil")
            .RetryUntilWindowEnd()
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_31624_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5-D 代码：＊能＊（德尔塔）（Magical/Raidwide/Lethal） · 雪仇 · 错峰雪仇", "[ST] P5-D Run: ****mi* (Delta Version) (Magical Raidwide / Lethal) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_31528_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5-D 盾连击S（Physical/TankBuster/Medium） · 圣盾阵", "[MT] P5-D Beyond Defense (Physical TankBuster / Medium) - Holy Sheltron")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p5_31528_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5-D 盾连击S（Physical/TankBuster/Medium） · 壁垒(仅物理)", "[MT] P5-D Beyond Defense (Physical TankBuster / Medium) - Bulwark (Physical only)")
            .UseCommand("mit.self.bulwark")
            .RetryUntilWindowEnd()
            .Confirm("bulwark", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_31528_1", TimelineAnchor.Impact, leadMs: 2200, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5-D 盾连击S（Physical/TankBuster/Medium） · 干预(cotank) · 支援搭档坦克", "[ST] P5-D Beyond Defense (Physical TankBuster / Medium) - Intervention [target=cotank] - support co-tank")
            .UseCommand("mit.ally.intervention", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p5_31528_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5-D 盾连击S（Physical/TankBuster/Medium） · 壁垒(仅物理)", "[ST] P5-D Beyond Defense (Physical TankBuster / Medium) - Bulwark (Physical only)")
            .UseCommand("mit.self.bulwark")
            .RetryUntilWindowEnd()
            .Confirm("bulwark", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_33196_2", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5-D 太阳射线（Magical/TankBuster/Lethal） · 预警(Lv100为极端防御) · 首段承伤 · 可选神圣领域", "[ST] P5-D Solar Ray (Magical TankBuster / Lethal) - Sentinel (Lv100: Guardian) - hit 1 - optional Hallowed Ground")
            .UseCommand("mit.self.sentinel")
            .RetryUntilWindowEnd()
            .Confirm("sentinel", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_33196_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5-D 太阳射线（Magical/TankBuster/Lethal） · 圣盾阵 · 首段承伤 · 可选神圣领域", "[ST] P5-D Solar Ray (Magical TankBuster / Lethal) - Holy Sheltron - hit 1 - optional Hallowed Ground")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();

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
            .Note("[MT] P5-D 太阳射线（Magical/TankBuster/Lethal） · 预警(Lv100为极端防御) · 二段承伤 · 可选神圣领域", "[MT] P5-D Solar Ray (Magical TankBuster / Lethal) - Sentinel (Lv100: Guardian) - hit 2 - optional Hallowed Ground")
            .UseCommand("mit.self.sentinel")
            .RetryUntilWindowEnd()
            .Confirm("sentinel", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_31489_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5-D 太阳射线（Magical/TankBuster/Lethal） · 圣盾阵 · 二段承伤 · 可选神圣领域", "[MT] P5-D Solar Ray (Magical TankBuster / Lethal) - Holy Sheltron - hit 2 - optional Hallowed Ground")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();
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
