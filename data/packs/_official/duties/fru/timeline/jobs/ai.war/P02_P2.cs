using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Fru.Warrior;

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
            .Note("[MT] P2 四剑斩（Physical/TankBuster/Lethal）· 铁壁 · 可选无敌处理", "[MT] P2 Quadruple Slap (Physical TankBuster / Lethal) - Rampart - optional invuln")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_40191_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 四剑斩（Physical/TankBuster/Lethal）· 戮罪 · 可选无敌处理", "[MT] P2 Quadruple Slap (Physical TankBuster / Lethal) - Damnation - optional invuln")
            .UseCommand("mit.self.vengeance")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_40191_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 四剑斩（Physical/TankBuster/Lethal）· 原初的血气 · 可选无敌处理", "[MT] P2 Quadruple Slap (Physical TankBuster / Lethal) - Bloodwhetting - optional invuln")
            .UseCommand("mit.self.bloodwhetting")
            .RetryUntilWindowEnd()
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_40191_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 四剑斩（Physical/TankBuster/Lethal）· 原初的勇猛(COTANK) · 支援主T", "[ST] P2 Quadruple Slap (Physical TankBuster / Lethal) - Nascent Flash [target=cotank] - support MT")
            .UseCommand("mit.ally.nascent_flash", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_40192_1", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 四剑斩（Physical/TankBuster/Lethal）· 退避 · 换T退避（受 tank_swap 控制）", "[MT] P2 Quadruple Slap (Physical TankBuster / Lethal) - Shirk - tank swap Shirk (gated by tank_swap)")
            .Run(TrySwapShirk);

        plan.OnMechanic("p2_40192_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 四剑斩（Physical/TankBuster/Lethal）· 铁壁 · 可选无敌处理", "[ST] P2 Quadruple Slap (Physical TankBuster / Lethal) - Rampart - optional invuln")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_40192_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 四剑斩（Physical/TankBuster/Lethal）· 戮罪 · 可选无敌处理", "[ST] P2 Quadruple Slap (Physical TankBuster / Lethal) - Damnation - optional invuln")
            .UseCommand("mit.self.vengeance")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_40192_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 四剑斩（Physical/TankBuster/Lethal）· 挑衅 · 换T挑衅（受 tank_swap 控制）", "[ST] P2 Quadruple Slap (Physical TankBuster / Lethal) - Provoke - tank swap Provoke (gated by tank_swap)")
            .Run(TrySwapProvoke);

        plan.OnMechanic("p2_40197_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 钻石星尘（Magical/Raidwide/Lethal）· 雪仇 · 错峰雪仇", "[MT] P2 Diamond Dust (Magical Raidwide / Lethal) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_40197_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 钻石星尘（Magical/Raidwide/Lethal）· 摆脱 · 错峰90s团减", "[MT] P2 Diamond Dust (Magical Raidwide / Lethal) - Shake It Off - staggered 90s party mit")
            .UseCommand("mit.party.shake_it_off")
            .RetryUntilWindowEnd()
            .Confirm("shake-it-off", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_40211_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 神圣射线（Magical/Raidwide/Lethal）· 雪仇 · 错峰雪仇", "[ST] P2 Hallowed Ray (Magical Raidwide / Lethal) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_40211_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 神圣射线（Magical/Raidwide/Lethal）· 摆脱 · 错峰90s团减", "[ST] P2 Hallowed Ray (Magical Raidwide / Lethal) - Shake It Off - staggered 90s party mit")
            .UseCommand("mit.party.shake_it_off")
            .RetryUntilWindowEnd()
            .Confirm("shake-it-off", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_40212_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 光之失控（Magical/Raidwide/Lethal）· 雪仇 · 错峰雪仇", "[MT] P2 Light Rampant (Magical Raidwide / Lethal) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_40212_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 光之失控（Magical/Raidwide/Lethal）· 摆脱 · 错峰90s团减", "[MT] P2 Light Rampant (Magical Raidwide / Lethal) - Shake It Off - staggered 90s party mit")
            .UseCommand("mit.party.shake_it_off")
            .RetryUntilWindowEnd()
            .Confirm("shake-it-off", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_40333_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 绝对零度（Magical/Raidwide/Lethal）· 雪仇 · 错峰雪仇", "[ST] P2 Absolute Zero (Magical Raidwide / Lethal) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_40333_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 绝对零度（Magical/Raidwide/Lethal）· 摆脱 · 错峰90s团减", "[ST] P2 Absolute Zero (Magical Raidwide / Lethal) - Shake It Off - staggered 90s party mit")
            .UseCommand("mit.party.shake_it_off")
            .RetryUntilWindowEnd()
            .Confirm("shake-it-off", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_40226_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 融合光波（Magical/Raidwide/Lethal）· 雪仇 · 错峰雪仇", "[MT] P2 Junction (Magical Raidwide / Lethal) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_40226_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 融合光波（Magical/Raidwide/Lethal）· 摆脱 · 错峰90s团减", "[MT] P2 Junction (Magical Raidwide / Lethal) - Shake It Off - staggered 90s party mit")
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
