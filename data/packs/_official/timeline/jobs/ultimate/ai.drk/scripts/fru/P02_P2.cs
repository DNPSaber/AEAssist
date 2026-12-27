using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Fru.DarkKnight;

public sealed class P02_P2Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey TbnKey = new("the-blackest-night");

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
            .Note("[MT] P2 四剑斩（Physical/TankBuster/Lethal）· 暗影卫 · 可选无敌处理", "[MT] P2 Quadruple Slap (Physical TankBuster / Lethal) - Shadowed Vigil - optional invuln")
            .UseCommand("mit.self.shadow_wall")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_40191_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 四剑斩（Physical/TankBuster/Lethal）· 奉献", "[MT] P2 Quadruple Slap (Physical TankBuster / Lethal) - Oblation")
            .UseCommand("mit.self.oblation")
            .RetryUntilWindowEnd()
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_40191_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 四剑斩（Physical/TankBuster/Lethal）· 至黑之夜 · 魔力充足时叠加黑盾", "[MT] P2 Quadruple Slap (Physical TankBuster / Lethal) - The Blackest Night - poll until MP ready")
            .Poll(TryBlackestNight);

        plan.OnMechanic("p2_40191_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 四剑斩（Physical/TankBuster/Lethal）· 奉献(COTANK) · 支援主T", "[ST] P2 Quadruple Slap (Physical TankBuster / Lethal) - Oblation [target=cotank] - support MT")
            .UseCommand("mit.ally.oblation", "target", TimelineValue.FromUtf8String("cotank"))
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
            .Note("[ST] P2 四剑斩（Physical/TankBuster/Lethal）· 暗影卫 · 可选无敌处理", "[ST] P2 Quadruple Slap (Physical TankBuster / Lethal) - Shadowed Vigil - optional invuln")
            .UseCommand("mit.self.shadow_wall")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_40192_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 四剑斩（Physical/TankBuster/Lethal）· 至黑之夜(COTANK) · 支援主T黑盾", "[ST] P2 Quadruple Slap (Physical TankBuster / Lethal) - The Blackest Night [target=cotank] - support MT")
            .UseCommand("mit.ally.blackest_night", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_40192_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 四剑斩（Physical/TankBuster/Lethal）· 挑衅 · 换T挑衅（受 tank_swap 控制）", "[ST] P2 Quadruple Slap (Physical TankBuster / Lethal) - Provoke - tank swap Provoke (gated by tank_swap)")
            .Run(TrySwapProvoke);

        plan.OnMechanic("p2_40197_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 钻石星尘（Magical/Raidwide/Lethal）· 暗黑布道 · 错峰90s魔减", "[MT] P2 Diamond Dust (Magical Raidwide / Lethal) - Dark Missionary - staggered 90s magic party mit")
            .UseCommand("mit.party.dark_missionary")
            .RetryUntilWindowEnd()
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_40197_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 钻石星尘（Magical/Raidwide/Lethal）· 雪仇 · 错峰雪仇", "[MT] P2 Diamond Dust (Magical Raidwide / Lethal) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_40211_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 神圣射线（Magical/Raidwide/Lethal）· 暗黑布道 · 错峰90s魔减", "[ST] P2 Hallowed Ray (Magical Raidwide / Lethal) - Dark Missionary - staggered 90s magic party mit")
            .UseCommand("mit.party.dark_missionary")
            .RetryUntilWindowEnd()
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_40211_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 神圣射线（Magical/Raidwide/Lethal）· 雪仇 · 错峰雪仇", "[ST] P2 Hallowed Ray (Magical Raidwide / Lethal) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_40212_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 光之失控（Magical/Raidwide/Lethal）· 暗黑布道 · 错峰90s魔减", "[MT] P2 Light Rampant (Magical Raidwide / Lethal) - Dark Missionary - staggered 90s magic party mit")
            .UseCommand("mit.party.dark_missionary")
            .RetryUntilWindowEnd()
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_40212_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 光之失控（Magical/Raidwide/Lethal）· 雪仇 · 错峰雪仇", "[MT] P2 Light Rampant (Magical Raidwide / Lethal) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_40218_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 光流侵蚀（Magical/TankBuster/Medium）· 至黑之夜 · 魔力充足时叠加黑盾", "[MT] P2 Luminous Hammer (Magical TankBuster / Medium) - The Blackest Night - poll until MP ready")
            .Poll(TryBlackestNight);

        plan.OnMechanic("p2_40218_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 光流侵蚀（Magical/TankBuster/Medium）· 弃明投暗", "[MT] P2 Luminous Hammer (Magical TankBuster / Medium) - Dark Mind")
            .UseCommand("mit.self.dark_mind")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_40218_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 光流侵蚀（Magical/TankBuster/Medium）· 弃明投暗", "[ST] P2 Luminous Hammer (Magical TankBuster / Medium) - Dark Mind")
            .UseCommand("mit.self.dark_mind")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_40333_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 绝对零度（Magical/Raidwide/Lethal）· 暗黑布道 · 错峰90s魔减", "[ST] P2 Absolute Zero (Magical Raidwide / Lethal) - Dark Missionary - staggered 90s magic party mit")
            .UseCommand("mit.party.dark_missionary")
            .RetryUntilWindowEnd()
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_40333_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 绝对零度（Magical/Raidwide/Lethal）· 雪仇 · 错峰雪仇", "[ST] P2 Absolute Zero (Magical Raidwide / Lethal) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_40226_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 融合光波（Magical/Raidwide/Lethal）· 暗黑布道 · 错峰90s魔减", "[MT] P2 Junction (Magical Raidwide / Lethal) - Dark Missionary - staggered 90s magic party mit")
            .UseCommand("mit.party.dark_missionary")
            .RetryUntilWindowEnd()
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);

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

    private static bool TryBlackestNight(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.Player.CurrentMp < 3000 || !FrameQuery.ActionReady(in frame, TbnKey))
            return false;

        ctx.InvokeCommand("mit.self.blackest_night");
        return true;
    }
}
