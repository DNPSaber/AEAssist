using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.DarkKnight;

public sealed class P05_P3Script : ITimelineJobScript
{
    private const string OptTankSwap = "tank_swap";
    private const string OptOn = "on";
    private const string CmdProvoke = "util.provoke";
    private const string CmdShirk = "ShirkOtherTank";

    private static readonly ActionCatalogKey TbnKey = new("the-blackest-night");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 32347, 40347);
        plan.AllowBurstWindow("p3", 92347, 100976);
        plan.AllowBurstWindow("p3", 212347, 218923);

        plan.OnMechanic("p3", "p3_9941_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 夷为平地 · 换T挑衅（受 tank_swap 控制）", "[ST] P3 Flatten - Swap Provoke (gated by tank_swap)")
            .Run(TryProvokeForSwap);

        plan.OnMechanic("p3", "p3_9941_2", TimelineAnchor.Impact, leadMs: 200, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 夷为平地 · 换T退避给 ST（受 tank_swap 控制）", "[MT] P3 Flatten - Swap Shirk to ST (gated by tank_swap)")
            .Run(TryShirkForSwap);

        plan.OnMechanic("p3", "p3_9941_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 夷为平地 · 换T挑衅（受 tank_swap 控制）", "[MT] P3 Flatten - Swap Provoke (gated by tank_swap)")
            .Run(TryProvokeForSwap);

        plan.OnMechanic("p3", "p3_9941_3", TimelineAnchor.Impact, leadMs: 200, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 夷为平地 · 换T退避给 MT（受 tank_swap 控制）", "[ST] P3 Flatten - Swap Shirk to MT (gated by tank_swap)")
            .Run(TryShirkForSwap);

        plan.OnMechanic("p3", "p3_9942_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 十亿核爆（Magical/Raidwide/Lethal）· 雪仇团减", "[MT] P3 Gigaflare (Magical Raidwide / Lethal) - Reprisal (party mit)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_9942_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 十亿核爆（Magical/Raidwide/Lethal）· 雪仇团减", "[MT] P3 Gigaflare (Magical Raidwide / Lethal) - Reprisal (party mit)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_9942_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 十亿核爆（Magical/Raidwide/Lethal）· 雪仇团减", "[ST] P3 Gigaflare (Magical Raidwide / Lethal) - Reprisal (party mit)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_9942_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 十亿核爆（Magical/Raidwide/Lethal）· 雪仇团减", "[ST] P3 Gigaflare (Magical Raidwide / Lethal) - Reprisal (party mit)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_9942_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 十亿核爆（魔法AOE）· 暗黑布道（Lv76+，70级同步不可用）", "[MT] P3 Gigaflare (Magical AoE) - Dark Missionary (Lv76+, unavailable at Lv70 sync)")
            .UseCommand("mit.party.dark_missionary")
            .RetryUntilWindowEnd()
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_9912_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 天崩地裂（魔法AOE）· 暗黑布道（Lv76+，70级同步不可用）", "[ST] P3 Heavensfall (Magical AoE) - Dark Missionary (Lv76+, unavailable at Lv70 sync)")
            .UseCommand("mit.party.dark_missionary")
            .RetryUntilWindowEnd()
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_9941_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 夷为平地（Physical/TankBuster/Lethal）· 铁壁20%减伤 [可选坦克无敌 / optional invuln (FFLogs 33%)]", "[MT] P3 Flatten (Physical TankBuster / Lethal) - Rampart (20% personal mit) [可选坦克无敌 / optional invuln (FFLogs 33%)]")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_9941_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 夷为平地（Physical/TankBuster/Lethal）· 铁壁20%减伤 [可选坦克无敌 / optional invuln (FFLogs 33%)]", "[ST] P3 Flatten (Physical TankBuster / Lethal) - Rampart (20% personal mit) [可选坦克无敌 / optional invuln (FFLogs 33%)]")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_9941_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 夷为平地（Physical/TankBuster/Lethal）· 铁壁20%减伤", "[MT] P3 Flatten (Physical TankBuster / Lethal) - Rampart (20% personal mit)")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_9941_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 夷为平地（Physical/TankBuster/Lethal）· 铁壁20%减伤", "[ST] P3 Flatten (Physical TankBuster / Lethal) - Rampart (20% personal mit)")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_9941_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 夷为平地（Physical/TankBuster/Lethal）· 铁壁20%减伤", "[MT] P3 Flatten (Physical TankBuster / Lethal) - Rampart (20% personal mit)")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_9941_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 夷为平地（Physical/TankBuster/Lethal）· 铁壁20%减伤", "[ST] P3 Flatten (Physical TankBuster / Lethal) - Rampart (20% personal mit)")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_9941_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 夷为平地（Physical/TankBuster/Lethal）· 暗影墙大减 [可选坦克无敌 / optional invuln (FFLogs 33%)]", "[MT] P3 Flatten (Physical TankBuster / Lethal) - Shadow Wall (major personal mit) [可选坦克无敌 / optional invuln (FFLogs 33%)]")
            .UseCommand("mit.self.shadow_wall")
            .RetryUntilWindowEnd()
            .Confirm("shadow-wall", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_9941_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 夷为平地（Physical/TankBuster/Lethal）· 暗影墙大减 [可选坦克无敌 / optional invuln (FFLogs 33%)]", "[ST] P3 Flatten (Physical TankBuster / Lethal) - Shadow Wall (major personal mit) [可选坦克无敌 / optional invuln (FFLogs 33%)]")
            .UseCommand("mit.self.shadow_wall")
            .RetryUntilWindowEnd()
            .Confirm("shadow-wall", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_9940_5", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 核爆吐息（Magical/TankBuster/High）· 暗影墙大减", "[MT] P3 Flare Breath (Magical TankBuster / High) - Shadow Wall (major personal mit)")
            .UseCommand("mit.self.shadow_wall")
            .RetryUntilWindowEnd()
            .Confirm("shadow-wall", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_9940_5", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 核爆吐息（Magical/TankBuster/High）· 暗影墙大减", "[ST] P3 Flare Breath (Magical TankBuster / High) - Shadow Wall (major personal mit)")
            .UseCommand("mit.self.shadow_wall")
            .RetryUntilWindowEnd()
            .Confirm("shadow-wall", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_9940_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 核爆吐息（魔法）· 弃明投暗", "[MT] P3 Flare Breath (Magical) - Dark Mind (magic mit)")
            .UseCommand("mit.self.dark_mind")
            .RetryUntilWindowEnd()
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_9940_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 核爆吐息（魔法）· 弃明投暗", "[ST] P3 Flare Breath (Magical) - Dark Mind (magic mit)")
            .UseCommand("mit.self.dark_mind")
            .RetryUntilWindowEnd()
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_9940_4", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 核爆吐息（魔法）· 弃明投暗", "[MT] P3 Flare Breath (Magical) - Dark Mind (magic mit)")
            .UseCommand("mit.self.dark_mind")
            .RetryUntilWindowEnd()
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_9940_4", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 核爆吐息（魔法）· 弃明投暗", "[ST] P3 Flare Breath (Magical) - Dark Mind (magic mit)")
            .UseCommand("mit.self.dark_mind")
            .RetryUntilWindowEnd()
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_9940_6", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 核爆吐息（魔法）· 弃明投暗", "[MT] P3 Flare Breath (Magical) - Dark Mind (magic mit)")
            .UseCommand("mit.self.dark_mind")
            .RetryUntilWindowEnd()
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_9940_6", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 核爆吐息（魔法）· 弃明投暗", "[ST] P3 Flare Breath (Magical) - Dark Mind (magic mit)")
            .UseCommand("mit.self.dark_mind")
            .RetryUntilWindowEnd()
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_9941_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 夷为平地 · 献奉（Lv82+，70级同步不可用）", "[MT] P3 Flatten - Oblation (Lv82+, unavailable at Lv70 sync)")
            .UseCommand("mit.self.oblation")
            .RetryUntilWindowEnd()
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_9941_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 夷为平地 · 献奉（Lv82+，70级同步不可用）", "[ST] P3 Flatten - Oblation (Lv82+, unavailable at Lv70 sync)")
            .UseCommand("mit.self.oblation")
            .RetryUntilWindowEnd()
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_9941_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 夷为平地 · 献奉（Lv82+，70级同步不可用）", "[MT] P3 Flatten - Oblation (Lv82+, unavailable at Lv70 sync)")
            .UseCommand("mit.self.oblation")
            .RetryUntilWindowEnd()
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_9941_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 夷为平地 · 献奉（Lv82+，70级同步不可用）", "[ST] P3 Flatten - Oblation (Lv82+, unavailable at Lv70 sync)")
            .UseCommand("mit.self.oblation")
            .RetryUntilWindowEnd()
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_9941_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 夷为平地 · 至黑之夜（轮询MP>=3000，Lv70） [可选坦克无敌 / optional invuln (FFLogs 44%)]", "[MT] P3 Flatten - The Blackest Night (poll MP>=3000, Lv70) [可选坦克无敌 / optional invuln (FFLogs 44%)]")
            .Poll(TryBlackestNight);

        plan.OnMechanic("p3", "p3_9941_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 夷为平地 · 至黑之夜（轮询MP>=3000，Lv70） [可选坦克无敌 / optional invuln (FFLogs 44%)]", "[ST] P3 Flatten - The Blackest Night (poll MP>=3000, Lv70) [可选坦克无敌 / optional invuln (FFLogs 44%)]")
            .Poll(TryBlackestNight);

        plan.OnMechanic("p3", "p3_9941_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 夷为平地 · 至黑之夜（轮询MP>=3000，Lv70） [可选坦克无敌 / optional invuln (FFLogs 33%)]", "[MT] P3 Flatten - The Blackest Night (poll MP>=3000, Lv70) [可选坦克无敌 / optional invuln (FFLogs 33%)]")
            .Poll(TryBlackestNight);

        plan.OnMechanic("p3", "p3_9941_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 夷为平地 · 至黑之夜（轮询MP>=3000，Lv70） [可选坦克无敌 / optional invuln (FFLogs 33%)]", "[ST] P3 Flatten - The Blackest Night (poll MP>=3000, Lv70) [可选坦克无敌 / optional invuln (FFLogs 33%)]")
            .Poll(TryBlackestNight);

        plan.OnMechanic("p3", "p3_9940_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 核爆吐息 · 至黑之夜（轮询MP>=3000，Lv70）", "[MT] P3 Flare Breath - The Blackest Night (poll MP>=3000, Lv70)")
            .Poll(TryBlackestNight);

        plan.OnMechanic("p3", "p3_9940_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 核爆吐息 · 至黑之夜（轮询MP>=3000，Lv70）", "[ST] P3 Flare Breath - The Blackest Night (poll MP>=3000, Lv70)")
            .Poll(TryBlackestNight);

        plan.OnMechanic("p3", "p3_9941_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 夷为平地 · 至黑之夜（轮询MP>=3000，Lv70）", "[MT] P3 Flatten - The Blackest Night (poll MP>=3000, Lv70)")
            .Poll(TryBlackestNight);

        plan.OnMechanic("p3", "p3_9941_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 夷为平地 · 至黑之夜（轮询MP>=3000，Lv70）", "[ST] P3 Flatten - The Blackest Night (poll MP>=3000, Lv70)")
            .Poll(TryBlackestNight);

        plan.OnMechanic("p3", "p3_9940_5", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 核爆吐息 · 至黑之夜（轮询MP>=3000，Lv70）", "[MT] P3 Flare Breath - The Blackest Night (poll MP>=3000, Lv70)")
            .Poll(TryBlackestNight);

        plan.OnMechanic("p3", "p3_9940_5", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 核爆吐息 · 至黑之夜（轮询MP>=3000，Lv70）", "[ST] P3 Flare Breath - The Blackest Night (poll MP>=3000, Lv70)")
            .Poll(TryBlackestNight);

        plan.OnMechanic("p3", "p3_9941_4", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 夷为平地 · 至黑之夜（轮询MP>=3000，Lv70）", "[MT] P3 Flatten - The Blackest Night (poll MP>=3000, Lv70)")
            .Poll(TryBlackestNight);

        plan.OnMechanic("p3", "p3_9941_4", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 夷为平地 · 至黑之夜（轮询MP>=3000，Lv70）", "[ST] P3 Flatten - The Blackest Night (poll MP>=3000, Lv70)")
            .Poll(TryBlackestNight);

        plan.OnMechanic("p3", "p3_9941_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 夷为平地 · 至黑之夜支援搭档（Lv70）", "[MT] P3 Flatten - The Blackest Night on co-tank (Lv70)")
            .Run(TryTbnCoTank);

        plan.OnMechanic("p3", "p3_9941_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 夷为平地 · 至黑之夜支援搭档（Lv70）", "[ST] P3 Flatten - The Blackest Night on co-tank (Lv70)")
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
