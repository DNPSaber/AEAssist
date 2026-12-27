using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.DarkKnight;

public sealed class P07_P5Script : ITimelineJobScript
{
    private const string OptTankSwap = "tank_swap";
    private const string OptOn = "on";
    private const string CmdProvoke = "util.provoke";
    private const string CmdShirk = "ShirkOtherTank";

    private static readonly ActionCatalogKey TbnKey = new("the-blackest-night");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 10606, 18606);
        plan.AllowBurstWindow("p5", 70606, 85606);
        plan.AllowBurstWindow("p5", 130606, 138606);
        plan.AllowBurstWindow("p5", 190606, 205606);
        plan.AllowBurstWindow("p5", 250606, 258606);

        plan.OnMechanic("p5", "p5_9964_2", TimelineAnchor.Impact, leadMs: 8500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5 无尽顿悟 · 换T挑衅（受 tank_swap 控制）", "[ST] P5 Morn Afah - Swap Provoke (gated by tank_swap)")
            .Run(TryProvokeForSwap);

        plan.OnMechanic("p5", "p5_9964_2", TimelineAnchor.Impact, leadMs: 6500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5 无尽顿悟 · 换T退避给 ST（受 tank_swap 控制）", "[MT] P5 Morn Afah - Swap Shirk to ST (gated by tank_swap)")
            .Run(TryShirkForSwap);

        plan.OnMechanic("p5", "p5_9964_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5 无尽顿悟（Magical/Raidwide/Lethal）· 雪仇团减", "[MT] P5 Morn Afah (Magical Raidwide / Lethal) - Reprisal (party mit)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5", "p5_9964_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5 无尽顿悟（Magical/Raidwide/Low）· 雪仇团减", "[MT] P5 Morn Afah (Magical Raidwide / Low) - Reprisal (party mit)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5", "p5_9964_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5 无尽顿悟（Magical/Raidwide/Lethal）· 雪仇团减", "[ST] P5 Morn Afah (Magical Raidwide / Lethal) - Reprisal (party mit)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5", "p5_9964_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5 无尽顿悟（Magical/Raidwide/Lethal）· 雪仇团减", "[ST] P5 Morn Afah (Magical Raidwide / Lethal) - Reprisal (party mit)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5", "p5_9964_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5 无尽顿悟（魔法AOE）· 暗黑布道（Lv76+，70级同步不可用）", "[MT] P5 Morn Afah (Magical AoE) - Dark Missionary (Lv76+, unavailable at Lv70 sync)")
            .UseCommand("mit.party.dark_missionary")
            .RetryUntilWindowEnd()
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5", "p5_9964_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5 无尽顿悟（魔法AOE）· 暗黑布道（Lv76+，70级同步不可用）", "[ST] P5 Morn Afah (Magical AoE) - Dark Missionary (Lv76+, unavailable at Lv70 sync)")
            .UseCommand("mit.party.dark_missionary")
            .RetryUntilWindowEnd()
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5", "p5_9964_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5 无尽顿悟（魔法AOE）· 暗黑布道（Lv76+，70级同步不可用）", "[ST] P5 Morn Afah (Magical AoE) - Dark Missionary (Lv76+, unavailable at Lv70 sync)")
            .UseCommand("mit.party.dark_missionary")
            .RetryUntilWindowEnd()
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5", "p5_9962_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5 死亡轮回（Magical/TankBuster/Lethal）· 铁壁20%减伤", "[MT] P5 Akh Morn (Magical TankBuster / Lethal) - Rampart (20% personal mit)")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5", "p5_9962_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5 死亡轮回（Magical/TankBuster/Lethal）· 铁壁20%减伤", "[ST] P5 Akh Morn (Magical TankBuster / Lethal) - Rampart (20% personal mit)")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5", "p5_9962_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5 死亡轮回（Magical/TankBuster/High）· 铁壁20%减伤 [可选坦克无敌单吃AM#3 / optional invuln (FFLogs 100%)]", "[MT] P5 Akh Morn (Magical TankBuster / High) - Rampart (20% personal mit) [可选坦克无敌单吃AM#3 / optional invuln (FFLogs 100%)]")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5", "p5_9962_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5 死亡轮回（Magical/TankBuster/High）· 铁壁20%减伤 [可选坦克无敌单吃AM#3 / optional invuln (FFLogs 100%)]", "[ST] P5 Akh Morn (Magical TankBuster / High) - Rampart (20% personal mit) [可选坦克无敌单吃AM#3 / optional invuln (FFLogs 100%)]")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5", "p5_9962_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5 死亡轮回（Magical/TankBuster/Lethal）· 暗影墙大减 [可选坦克无敌单吃AM#2 / optional invuln (FFLogs 100%)]", "[MT] P5 Akh Morn (Magical TankBuster / Lethal) - Shadow Wall (major personal mit) [可选坦克无敌单吃AM#2 / optional invuln (FFLogs 100%)]")
            .UseCommand("mit.self.shadow_wall")
            .RetryUntilWindowEnd()
            .Confirm("shadow-wall", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5", "p5_9962_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5 死亡轮回（Magical/TankBuster/Lethal）· 暗影墙大减 [可选坦克无敌单吃AM#2 / optional invuln (FFLogs 100%)]", "[ST] P5 Akh Morn (Magical TankBuster / Lethal) - Shadow Wall (major personal mit) [可选坦克无敌单吃AM#2 / optional invuln (FFLogs 100%)]")
            .UseCommand("mit.self.shadow_wall")
            .RetryUntilWindowEnd()
            .Confirm("shadow-wall", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5", "p5_9962_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5 死亡轮回（魔法）· 弃明投暗", "[MT] P5 Akh Morn (Magical) - Dark Mind (magic mit)")
            .UseCommand("mit.self.dark_mind")
            .RetryUntilWindowEnd()
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5", "p5_9962_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5 死亡轮回（魔法）· 弃明投暗", "[ST] P5 Akh Morn (Magical) - Dark Mind (magic mit)")
            .UseCommand("mit.self.dark_mind")
            .RetryUntilWindowEnd()
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5", "p5_9962_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5 死亡轮回（魔法）· 弃明投暗", "[MT] P5 Akh Morn (Magical) - Dark Mind (magic mit)")
            .UseCommand("mit.self.dark_mind")
            .RetryUntilWindowEnd()
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5", "p5_9962_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5 死亡轮回（魔法）· 弃明投暗", "[ST] P5 Akh Morn (Magical) - Dark Mind (magic mit)")
            .UseCommand("mit.self.dark_mind")
            .RetryUntilWindowEnd()
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5", "p5_9962_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5 死亡轮回 · 献奉（Lv82+，70级同步不可用）", "[MT] P5 Akh Morn - Oblation (Lv82+, unavailable at Lv70 sync)")
            .UseCommand("mit.self.oblation")
            .RetryUntilWindowEnd()
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5", "p5_9962_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5 死亡轮回 · 献奉（Lv82+，70级同步不可用）", "[ST] P5 Akh Morn - Oblation (Lv82+, unavailable at Lv70 sync)")
            .UseCommand("mit.self.oblation")
            .RetryUntilWindowEnd()
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5", "p5_9962_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5 死亡轮回 · 献奉（Lv82+，70级同步不可用）", "[MT] P5 Akh Morn - Oblation (Lv82+, unavailable at Lv70 sync)")
            .UseCommand("mit.self.oblation")
            .RetryUntilWindowEnd()
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5", "p5_9962_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5 死亡轮回 · 献奉（Lv82+，70级同步不可用）", "[ST] P5 Akh Morn - Oblation (Lv82+, unavailable at Lv70 sync)")
            .UseCommand("mit.self.oblation")
            .RetryUntilWindowEnd()
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5", "p5_9962_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5 死亡轮回 · 至黑之夜（轮询MP>=3000，Lv70）", "[MT] P5 Akh Morn - The Blackest Night (poll MP>=3000, Lv70)")
            .Poll(TryBlackestNight);

        plan.OnMechanic("p5", "p5_9962_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5 死亡轮回 · 至黑之夜（轮询MP>=3000，Lv70）", "[ST] P5 Akh Morn - The Blackest Night (poll MP>=3000, Lv70)")
            .Poll(TryBlackestNight);

        plan.OnMechanic("p5", "p5_9962_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5 死亡轮回 · 至黑之夜（轮询MP>=3000，Lv70） [可选坦克无敌单吃AM#2 / optional invuln (FFLogs 100%)]", "[MT] P5 Akh Morn - The Blackest Night (poll MP>=3000, Lv70) [可选坦克无敌单吃AM#2 / optional invuln (FFLogs 100%)]")
            .Poll(TryBlackestNight);

        plan.OnMechanic("p5", "p5_9962_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5 死亡轮回 · 至黑之夜（轮询MP>=3000，Lv70） [可选坦克无敌单吃AM#2 / optional invuln (FFLogs 100%)]", "[ST] P5 Akh Morn - The Blackest Night (poll MP>=3000, Lv70) [可选坦克无敌单吃AM#2 / optional invuln (FFLogs 100%)]")
            .Poll(TryBlackestNight);

        plan.OnMechanic("p5", "p5_9962_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5 死亡轮回 · 至黑之夜（轮询MP>=3000，Lv70） [可选坦克无敌单吃AM#3 / optional invuln (FFLogs 100%)]", "[MT] P5 Akh Morn - The Blackest Night (poll MP>=3000, Lv70) [可选坦克无敌单吃AM#3 / optional invuln (FFLogs 100%)]")
            .Poll(TryBlackestNight);

        plan.OnMechanic("p5", "p5_9962_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5 死亡轮回 · 至黑之夜（轮询MP>=3000，Lv70） [可选坦克无敌单吃AM#3 / optional invuln (FFLogs 100%)]", "[ST] P5 Akh Morn - The Blackest Night (poll MP>=3000, Lv70) [可选坦克无敌单吃AM#3 / optional invuln (FFLogs 100%)]")
            .Poll(TryBlackestNight);

        plan.OnMechanic("p5", "p5_9962_4", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5 死亡轮回 · 至黑之夜（轮询MP>=3000，Lv70）", "[MT] P5 Akh Morn - The Blackest Night (poll MP>=3000, Lv70)")
            .Poll(TryBlackestNight);

        plan.OnMechanic("p5", "p5_9962_4", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5 死亡轮回 · 至黑之夜（轮询MP>=3000，Lv70）", "[ST] P5 Akh Morn - The Blackest Night (poll MP>=3000, Lv70)")
            .Poll(TryBlackestNight);

        plan.OnMechanic("p5", "p5_9962_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5 死亡轮回 · 至黑之夜支援搭档（Lv70）", "[MT] P5 Akh Morn - The Blackest Night on co-tank (Lv70)")
            .Run(TryTbnCoTank);

        plan.OnMechanic("p5", "p5_9962_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5 死亡轮回 · 至黑之夜支援搭档（Lv70）", "[ST] P5 Akh Morn - The Blackest Night on co-tank (Lv70)")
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
