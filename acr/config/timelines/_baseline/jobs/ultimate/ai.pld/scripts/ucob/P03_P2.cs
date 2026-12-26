using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.Paladin;

public sealed class P03_P2Script : ITimelineJobScript
{
    private const string OptTankSwap = "tank_swap";
    private const string OptOn = "on";
    private const string CmdProvoke = "util.provoke";
    private const string CmdShirk = "ShirkOtherTank";

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 0, 4355);
        plan.AllowBurstWindow("p2", 49355, 57355);
        plan.AllowBurstWindow("p2", 109355, 124355);

        plan.OnMechanic("p2", "p2_9910_1", TimelineAnchor.Impact, leadMs: 2400, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 凶鸟尖喙 · 换T挑衅（受 tank_swap 控制）", "[MT] P2 Ravensbeak - Swap Provoke (gated by tank_swap)")
            .Run(TryProvokeForSwap);

        plan.OnMechanic("p2", "p2_9910_1", TimelineAnchor.Impact, leadMs: 200, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 凶鸟尖喙 · 换T退避给 MT（受 tank_swap 控制）", "[ST] P2 Ravensbeak - Swap Shirk to MT (gated by tank_swap)")
            .Run(TryShirkForSwap);

        plan.OnMechanic("p2", "p2_9917_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 热离子光束（Magical/Raidwide/High）· 雪仇团减", "[MT] P2 Thermionic Beam (Magical Raidwide / High) - Reprisal (party mit)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2", "p2_9925_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 烈火球（Magical/Raidwide/Low）· 雪仇团减", "[ST] P2 Fireball (Magical Raidwide / Low) - Reprisal (party mit)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2", "p2_9925_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 烈火球（Magical/Raidwide/Low）· 神圣幕帘群盾", "[MT] P2 Fireball (Magical Raidwide / Low) - Divine Veil (party shield)")
            .UseCommand("mit.party.divine_veil")
            .RetryUntilWindowEnd()
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2", "p2_9917_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 热离子光束（Magical/Raidwide/High）· 武装戍卫15%团减", "[MT] P2 Thermionic Beam (Magical Raidwide / High) - Passage of Arms (party 15% mit)")
            .UseCommand("mit.party.passage_of_arms")
            .RetryUntilWindowEnd()
            .Confirm("passage-of-arms", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2", "p2_9909_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 巴哈姆特之爪（Physical/TankBuster/High）· 预警大减", "[MT] P2 Bahamut's Claw (Physical TankBuster / High) - Sentinel (major personal mit)")
            .UseCommand("mit.self.sentinel")
            .RetryUntilWindowEnd()
            .Confirm("sentinel", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2", "p2_9909_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 巴哈姆特之爪（Physical/TankBuster/High）· 预警大减", "[ST] P2 Bahamut's Claw (Physical TankBuster / High) - Sentinel (major personal mit)")
            .UseCommand("mit.self.sentinel")
            .RetryUntilWindowEnd()
            .Confirm("sentinel", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2", "p2_9910_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 凶鸟尖喙（物理死刑）· 壁垒格挡（Lv52）", "[MT] P2 Ravensbeak (Physical TB) - Bulwark (block rate, Lv52)")
            .UseCommand("mit.self.bulwark")
            .RetryUntilWindowEnd()
            .Confirm("bulwark", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2", "p2_9910_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 凶鸟尖喙（物理死刑）· 壁垒格挡（Lv52）", "[ST] P2 Ravensbeak (Physical TB) - Bulwark (block rate, Lv52)")
            .UseCommand("mit.self.bulwark")
            .RetryUntilWindowEnd()
            .Confirm("bulwark", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2", "p2_9909_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 巴哈姆特之爪（Physical/TankBuster/High）· 盾阵（70级同步）", "[MT] P2 Bahamut's Claw (Physical TankBuster / High) - Sheltron (Lv70 synced)")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2", "p2_9909_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 巴哈姆特之爪（Physical/TankBuster/High）· 盾阵（70级同步）", "[ST] P2 Bahamut's Claw (Physical TankBuster / High) - Sheltron (Lv70 synced)")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2", "p2_9910_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 凶鸟尖喙（Physical/TankBuster/High）· 盾阵（70级同步）", "[MT] P2 Ravensbeak (Physical TankBuster / High) - Sheltron (Lv70 synced)")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2", "p2_9910_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 凶鸟尖喙（Physical/TankBuster/High）· 盾阵（70级同步）", "[ST] P2 Ravensbeak (Physical TankBuster / High) - Sheltron (Lv70 synced)")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2", "p2_9910_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 凶鸟尖喙 · 干预支援搭档（Lv62）", "[MT] P2 Ravensbeak - Intervention on co-tank (Lv62)")
            .UseCommand("mit.ally.intervention", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2", "p2_9910_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 凶鸟尖喙 · 干预支援搭档（Lv62）", "[ST] P2 Ravensbeak - Intervention on co-tank (Lv62)")
            .UseCommand("mit.ally.intervention", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();
    }

    private static void TryProvokeForSwap(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (ctx.GetOptionEquals(OptTankSwap, OptOn))
        {
            ctx.InvokeCommand(CmdProvoke);
        }
    }

    private static void TryShirkForSwap(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (ctx.GetOptionEquals(OptTankSwap, OptOn))
        {
            ctx.InvokeCommand(CmdShirk);
        }
    }
}
