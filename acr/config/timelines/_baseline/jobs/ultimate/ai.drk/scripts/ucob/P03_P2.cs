using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.DarkKnight;

public sealed class P03_P2Script : ITimelineJobScript
{
    private const string OptTankSwap = "tank_swap";
    private const string OptOn = "on";
    private const string CmdProvoke = "util.provoke";
    private const string CmdShirk = "ShirkOtherTank";

    private static readonly ActionCatalogKey TbnKey = new("the-blackest-night");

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
            .Note("[MT] P2 烈火球（魔法AOE）· 暗黑布道（Lv76+，70级同步不可用）", "[MT] P2 Fireball (Magical AoE) - Dark Missionary (Lv76+, unavailable at Lv70 sync)")
            .UseCommand("mit.party.dark_missionary")
            .RetryUntilWindowEnd()
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2", "p2_9909_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 巴哈姆特之爪（Physical/TankBuster/High）· 暗影墙大减", "[MT] P2 Bahamut's Claw (Physical TankBuster / High) - Shadow Wall (major personal mit)")
            .UseCommand("mit.self.shadow_wall")
            .RetryUntilWindowEnd()
            .Confirm("shadow-wall", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2", "p2_9909_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 巴哈姆特之爪（Physical/TankBuster/High）· 暗影墙大减", "[ST] P2 Bahamut's Claw (Physical TankBuster / High) - Shadow Wall (major personal mit)")
            .UseCommand("mit.self.shadow_wall")
            .RetryUntilWindowEnd()
            .Confirm("shadow-wall", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2", "p2_9927_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 雷光链（魔法）· 弃明投暗", "[MT] P2 Chain Lightning (Magical) - Dark Mind (magic mit)")
            .UseCommand("mit.self.dark_mind")
            .RetryUntilWindowEnd()
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2", "p2_9927_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 雷光链（魔法）· 弃明投暗", "[ST] P2 Chain Lightning (Magical) - Dark Mind (magic mit)")
            .UseCommand("mit.self.dark_mind")
            .RetryUntilWindowEnd()
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2", "p2_9910_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 凶鸟尖喙 · 献奉（Lv82+，70级同步不可用）", "[MT] P2 Ravensbeak - Oblation (Lv82+, unavailable at Lv70 sync)")
            .UseCommand("mit.self.oblation")
            .RetryUntilWindowEnd()
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2", "p2_9910_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 凶鸟尖喙 · 献奉（Lv82+，70级同步不可用）", "[ST] P2 Ravensbeak - Oblation (Lv82+, unavailable at Lv70 sync)")
            .UseCommand("mit.self.oblation")
            .RetryUntilWindowEnd()
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2", "p2_9909_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 巴哈姆特之爪 · 至黑之夜（轮询MP>=3000，Lv70）", "[MT] P2 Bahamut's Claw - The Blackest Night (poll MP>=3000, Lv70)")
            .Poll(TryBlackestNight);

        plan.OnMechanic("p2", "p2_9909_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 巴哈姆特之爪 · 至黑之夜（轮询MP>=3000，Lv70）", "[ST] P2 Bahamut's Claw - The Blackest Night (poll MP>=3000, Lv70)")
            .Poll(TryBlackestNight);

        plan.OnMechanic("p2", "p2_9909_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 巴哈姆特之爪 · 至黑之夜（轮询MP>=3000，Lv70）", "[MT] P2 Bahamut's Claw - The Blackest Night (poll MP>=3000, Lv70)")
            .Poll(TryBlackestNight);

        plan.OnMechanic("p2", "p2_9909_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 巴哈姆特之爪 · 至黑之夜（轮询MP>=3000，Lv70）", "[ST] P2 Bahamut's Claw - The Blackest Night (poll MP>=3000, Lv70)")
            .Poll(TryBlackestNight);

        plan.OnMechanic("p2", "p2_9910_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 凶鸟尖喙 · 至黑之夜（轮询MP>=3000，Lv70）", "[MT] P2 Ravensbeak - The Blackest Night (poll MP>=3000, Lv70)")
            .Poll(TryBlackestNight);

        plan.OnMechanic("p2", "p2_9910_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 凶鸟尖喙 · 至黑之夜（轮询MP>=3000，Lv70）", "[ST] P2 Ravensbeak - The Blackest Night (poll MP>=3000, Lv70)")
            .Poll(TryBlackestNight);

        plan.OnMechanic("p2", "p2_9910_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 凶鸟尖喙 · 至黑之夜支援搭档（Lv70）", "[MT] P2 Ravensbeak - The Blackest Night on co-tank (Lv70)")
            .Run(TryTbnCoTank);

        plan.OnMechanic("p2", "p2_9910_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 凶鸟尖喙 · 至黑之夜支援搭档（Lv70）", "[ST] P2 Ravensbeak - The Blackest Night on co-tank (Lv70)")
            .Run(TryTbnCoTank);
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

    private static bool TryBlackestNight(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.Player.CurrentMp < 3000 || !FrameQuery.ActionReady(in frame, TbnKey))
            return false;

        ctx.InvokeCommand("mit.self.blackest_night");
        return true;
    }

    private static void TryTbnCoTank(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.Player.CurrentMp >= 3000 && FrameQuery.ActionReady(in frame, TbnKey))
            ctx.InvokeCommand("mit.ally.blackest_night", "target", TimelineValue.FromUtf8String("cotank"));
    }
}
