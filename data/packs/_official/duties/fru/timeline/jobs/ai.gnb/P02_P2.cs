using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Fru.Gunbreaker;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 17047, 25047);
        plan.AllowBurstWindow("p2", 77047, 92047);
        plan.HoldBurstWindow("p2", 179036, 204787);
        plan.AllowBurstWindow("p2", 204787, 219787);
        plan.AllowBurstWindow("p2", 257047, 265047);

        plan.OnMechanic("p2_40191_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 四剑斩（Physical/TankBuster/Lethal）· 大星云 · 可选无敌处理", "[MT] P2 Quadruple Slap (Physical TankBuster / Lethal) - Great Nebula - optional invuln")
            .UseCommand("mit.self.nebula")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_40191_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 四剑斩（Physical/TankBuster/Lethal）· 铁壁 · 可选无敌处理", "[MT] P2 Quadruple Slap (Physical TankBuster / Lethal) - Rampart - optional invuln")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_40191_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 四剑斩（Physical/TankBuster/Lethal）· 伪装", "[MT] P2 Quadruple Slap (Physical TankBuster / Lethal) - Camouflage")
            .UseCommand("mit.self.camouflage")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_40191_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 四剑斩（Physical/TankBuster/Lethal）· 刚玉之心 · 可选无敌处理", "[MT] P2 Quadruple Slap (Physical TankBuster / Lethal) - Heart of Corundum - optional invuln")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_40191_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 四剑斩（Physical/TankBuster/Lethal）· 极光(COTANK) · 支援主T", "[ST] P2 Quadruple Slap (Physical TankBuster / Lethal) - Aurora [target=cotank] - support MT")
            .UseCommand("mit.ally.aurora", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_40191_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 四剑斩（Physical/TankBuster/Lethal）· 刚玉之心(COTANK) · 支援主T", "[ST] P2 Quadruple Slap (Physical TankBuster / Lethal) - Heart of Corundum [target=cotank] - support MT")
            .UseCommand("mit.ally.heart_of_corundum", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_40192_1", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 四剑斩（Physical/TankBuster/Lethal）· 退避 · 换T退避（受 tank_swap 控制）", "[MT] P2 Quadruple Slap (Physical TankBuster / Lethal) - Shirk - tank swap Shirk (gated by tank_swap)")
            .Run(TrySwapShirk);

        plan.OnMechanic("p2_40192_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 四剑斩（Physical/TankBuster/Lethal）· 大星云 · 可选无敌处理", "[ST] P2 Quadruple Slap (Physical TankBuster / Lethal) - Great Nebula - optional invuln")
            .UseCommand("mit.self.nebula")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_40192_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 四剑斩（Physical/TankBuster/Lethal）· 铁壁 · 可选无敌处理", "[ST] P2 Quadruple Slap (Physical TankBuster / Lethal) - Rampart - optional invuln")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_40192_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 四剑斩（Physical/TankBuster/Lethal）· 伪装", "[ST] P2 Quadruple Slap (Physical TankBuster / Lethal) - Camouflage")
            .UseCommand("mit.self.camouflage")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_40192_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 四剑斩（Physical/TankBuster/Lethal）· 挑衅 · 换T挑衅（受 tank_swap 控制）", "[ST] P2 Quadruple Slap (Physical TankBuster / Lethal) - Provoke - tank swap Provoke (gated by tank_swap)")
            .Run(TrySwapProvoke);

        plan.OnMechanic("p2_40197_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 钻石星尘（Magical/Raidwide/Lethal）· 光之心 · 错峰90s魔减", "[MT] P2 Diamond Dust (Magical Raidwide / Lethal) - Heart of Light - staggered 90s magic party mit")
            .UseCommand("mit.party.heart_of_light")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-light", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_40197_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 钻石星尘（Magical/Raidwide/Lethal）· 雪仇 · 错峰雪仇", "[MT] P2 Diamond Dust (Magical Raidwide / Lethal) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_40211_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 神圣射线（Magical/Raidwide/Lethal）· 光之心 · 错峰90s魔减", "[ST] P2 Hallowed Ray (Magical Raidwide / Lethal) - Heart of Light - staggered 90s magic party mit")
            .UseCommand("mit.party.heart_of_light")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-light", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_40211_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 神圣射线（Magical/Raidwide/Lethal）· 雪仇 · 错峰雪仇", "[ST] P2 Hallowed Ray (Magical Raidwide / Lethal) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_40212_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 光之失控（Magical/Raidwide/Lethal）· 光之心 · 错峰90s魔减", "[MT] P2 Light Rampant (Magical Raidwide / Lethal) - Heart of Light - staggered 90s magic party mit")
            .UseCommand("mit.party.heart_of_light")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-light", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_40212_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 光之失控（Magical/Raidwide/Lethal）· 雪仇 · 错峰雪仇", "[MT] P2 Light Rampant (Magical Raidwide / Lethal) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_40333_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 绝对零度（Magical/Raidwide/Lethal）· 光之心 · 错峰90s魔减", "[ST] P2 Absolute Zero (Magical Raidwide / Lethal) - Heart of Light - staggered 90s magic party mit")
            .UseCommand("mit.party.heart_of_light")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-light", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_40333_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 绝对零度（Magical/Raidwide/Lethal）· 雪仇 · 错峰雪仇", "[ST] P2 Absolute Zero (Magical Raidwide / Lethal) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_40226_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 融合光波（Magical/Raidwide/Lethal）· 光之心 · 错峰90s魔减", "[MT] P2 Junction (Magical Raidwide / Lethal) - Heart of Light - staggered 90s magic party mit")
            .UseCommand("mit.party.heart_of_light")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-light", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_40226_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 融合光波（Magical/Raidwide/Lethal）· 雪仇 · 错峰雪仇", "[MT] P2 Junction (Magical Raidwide / Lethal) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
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
