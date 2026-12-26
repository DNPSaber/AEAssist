using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Warrior;

public sealed class P06_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.DeclareOption("tank_swap", "自动换T (挑衅/退避)", "on", "on", "off");

        plan.AllowBurstWindow("p5", 19301, 24605);

        plan.OnMechanic("p5_33196_1", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5-D 太阳射线（Magical/TankBuster/Lethal） · 铁壁 · 首段承伤 · 可选死斗", "[MT] P5-D Solar Ray (Magical TankBuster / Lethal) - Rampart - hit 1 - optional Holmgang")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_33196_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5-D 太阳射线（Magical/TankBuster/Lethal） · 原初的血气 · 首段承伤 · 可选死斗", "[MT] P5-D Solar Ray (Magical TankBuster / Lethal) - Bloodwhetting - hit 1 - optional Holmgang")
            .UseCommand("mit.self.bloodwhetting")
            .RetryUntilWindowEnd()
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);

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
            .Note("[ST] P5-D 太阳射线（Magical/TankBuster/Lethal） · 铁壁 · 二段承伤 · 可选死斗", "[ST] P5-D Solar Ray (Magical TankBuster / Lethal) - Rampart - hit 2 - optional Holmgang")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_31489_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5-D 太阳射线（Magical/TankBuster/Lethal） · 原初的血气 · 二段承伤 · 可选死斗", "[ST] P5-D Solar Ray (Magical TankBuster / Lethal) - Bloodwhetting - hit 2 - optional Holmgang")
            .UseCommand("mit.self.bloodwhetting")
            .RetryUntilWindowEnd()
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_31624_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5-D 代码：＊能＊（德尔塔）（Magical/Raidwide/Lethal） · 摆脱 · 错峰90s团减", "[MT] P5-D Run: ****mi* (Delta Version) (Magical Raidwide / Lethal) - Shake It Off - staggered 90s party mit")
            .UseCommand("mit.party.shake_it_off")
            .RetryUntilWindowEnd()
            .Confirm("shake-it-off", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_31624_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5-D 代码：＊能＊（德尔塔）（Magical/Raidwide/Lethal） · 雪仇 · 错峰雪仇", "[ST] P5-D Run: ****mi* (Delta Version) (Magical Raidwide / Lethal) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_31528_1", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5-D 盾连击S（Physical/TankBuster/Medium） · 战栗", "[MT] P5-D Beyond Defense (Physical TankBuster / Medium) - Thrill of Battle")
            .UseCommand("mit.self.thrill")
            .RetryUntilWindowEnd()
            .Confirm("thrill-of-battle", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_31528_1", TimelineAnchor.Impact, leadMs: 2200, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5-D 盾连击S（Physical/TankBuster/Medium） · 原初的勇猛(cotank) · 支援搭档坦克", "[ST] P5-D Beyond Defense (Physical TankBuster / Medium) - Nascent Flash [target=cotank] - support co-tank")
            .UseCommand("mit.ally.nascent_flash", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p5_33196_2", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5-D 太阳射线（Magical/TankBuster/Lethal） · 复仇(Lv100为戮罪) · 首段承伤 · 可选死斗", "[ST] P5-D Solar Ray (Magical TankBuster / Lethal) - Vengeance (Lv100: Damnation) - hit 1 - optional Holmgang")
            .UseCommand("mit.self.vengeance")
            .RetryUntilWindowEnd()
            .Confirm("vengeance", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_33196_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5-D 太阳射线（Magical/TankBuster/Lethal） · 原初的血气 · 首段承伤 · 可选死斗", "[ST] P5-D Solar Ray (Magical TankBuster / Lethal) - Bloodwhetting - hit 1 - optional Holmgang")
            .UseCommand("mit.self.bloodwhetting")
            .RetryUntilWindowEnd()
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);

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
            .Note("[MT] P5-D 太阳射线（Magical/TankBuster/Lethal） · 复仇(Lv100为戮罪) · 二段承伤 · 可选死斗", "[MT] P5-D Solar Ray (Magical TankBuster / Lethal) - Vengeance (Lv100: Damnation) - hit 2 - optional Holmgang")
            .UseCommand("mit.self.vengeance")
            .RetryUntilWindowEnd()
            .Confirm("vengeance", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_31489_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5-D 太阳射线（Magical/TankBuster/Lethal） · 原初的血气 · 二段承伤 · 可选死斗", "[MT] P5-D Solar Ray (Magical TankBuster / Lethal) - Bloodwhetting - hit 2 - optional Holmgang")
            .UseCommand("mit.self.bloodwhetting")
            .RetryUntilWindowEnd()
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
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
