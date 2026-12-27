using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Gunbreaker;

public sealed class P06_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.DeclareOption("tank_swap", "自动换T (挑衅/退避)", "on", "on", "off");

        plan.AllowBurstWindow("p5", 19301, 24605);

        plan.OnMechanic("p5_33196_1", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5-D 太阳射线（Magical/TankBuster/Lethal） · 铁壁 · 首段承伤 · 可选超火流星", "[MT] P5-D Solar Ray (Magical TankBuster / Lethal) - Rampart - hit 1 - optional Superbolide")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_33196_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5-D 太阳射线（Magical/TankBuster/Lethal） · 刚玉之心 · 首段承伤 · 可选超火流星", "[MT] P5-D Solar Ray (Magical TankBuster / Lethal) - Heart of Corundum - hit 1 - optional Superbolide")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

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
            .Note("[ST] P5-D 太阳射线（Magical/TankBuster/Lethal） · 铁壁 · 二段承伤 · 可选超火流星", "[ST] P5-D Solar Ray (Magical TankBuster / Lethal) - Rampart - hit 2 - optional Superbolide")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_31489_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5-D 太阳射线（Magical/TankBuster/Lethal） · 刚玉之心 · 二段承伤 · 可选超火流星", "[ST] P5-D Solar Ray (Magical TankBuster / Lethal) - Heart of Corundum - hit 2 - optional Superbolide")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_31624_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5-D 代码：＊能＊（德尔塔）（Magical/Raidwide/Lethal） · 光之心 · 错峰90s团减", "[MT] P5-D Run: ****mi* (Delta Version) (Magical Raidwide / Lethal) - Heart of Light - staggered 90s party mit")
            .UseCommand("mit.party.heart_of_light")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-light", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_31624_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5-D 代码：＊能＊（德尔塔）（Magical/Raidwide/Lethal） · 雪仇 · 错峰雪仇", "[ST] P5-D Run: ****mi* (Delta Version) (Magical Raidwide / Lethal) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_31528_1", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5-D 盾连击S（Physical/TankBuster/Medium） · 极光", "[MT] P5-D Beyond Defense (Physical TankBuster / Medium) - Aurora")
            .UseCommand("mit.self.aurora")
            .RetryUntilWindowEnd()
            .Confirm("aurora", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_31528_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5-D 盾连击S（Physical/TankBuster/Medium） · 伪装(仅物理)", "[MT] P5-D Beyond Defense (Physical TankBuster / Medium) - Camouflage (Physical only)")
            .UseCommand("mit.self.camouflage")
            .RetryUntilWindowEnd()
            .Confirm("camouflage", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_31528_1", TimelineAnchor.Impact, leadMs: 2200, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5-D 盾连击S（Physical/TankBuster/Medium） · 刚玉之心(cotank) · 支援搭档坦克", "[ST] P5-D Beyond Defense (Physical TankBuster / Medium) - Heart of Corundum [target=cotank] - support co-tank")
            .UseCommand("mit.ally.heart_of_corundum", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p5_31528_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5-D 盾连击S（Physical/TankBuster/Medium） · 伪装(仅物理)", "[ST] P5-D Beyond Defense (Physical TankBuster / Medium) - Camouflage (Physical only)")
            .UseCommand("mit.self.camouflage")
            .RetryUntilWindowEnd()
            .Confirm("camouflage", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_33196_2", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5-D 太阳射线（Magical/TankBuster/Lethal） · 星云(Lv100为大星云) · 首段承伤 · 可选超火流星", "[ST] P5-D Solar Ray (Magical TankBuster / Lethal) - Nebula (Lv100: Great Nebula) - hit 1 - optional Superbolide")
            .UseCommand("mit.self.nebula")
            .RetryUntilWindowEnd()
            .Confirm("nebula", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_33196_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5-D 太阳射线（Magical/TankBuster/Lethal） · 刚玉之心 · 首段承伤 · 可选超火流星", "[ST] P5-D Solar Ray (Magical TankBuster / Lethal) - Heart of Corundum - hit 1 - optional Superbolide")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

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
            .Note("[MT] P5-D 太阳射线（Magical/TankBuster/Lethal） · 星云(Lv100为大星云) · 二段承伤 · 可选超火流星", "[MT] P5-D Solar Ray (Magical TankBuster / Lethal) - Nebula (Lv100: Great Nebula) - hit 2 - optional Superbolide")
            .UseCommand("mit.self.nebula")
            .RetryUntilWindowEnd()
            .Confirm("nebula", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_31489_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5-D 太阳射线（Magical/TankBuster/Lethal） · 刚玉之心 · 二段承伤 · 可选超火流星", "[MT] P5-D Solar Ray (Magical TankBuster / Lethal) - Heart of Corundum - hit 2 - optional Superbolide")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);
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
