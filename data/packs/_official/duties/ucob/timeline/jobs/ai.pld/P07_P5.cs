using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.Paladin;

public sealed class P07_P5Script : ITimelineJobScript
{
    private const string OptTankSwap = "tank_swap";
    private const string OptOn = "on";
    private const string CmdProvoke = "util.provoke";
    private const string CmdShirk = "ShirkOtherTank";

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
            .Note("[MT] P5 无尽顿悟（Magical/Raidwide/Lethal）· 神圣幕帘群盾", "[MT] P5 Morn Afah (Magical Raidwide / Lethal) - Divine Veil (party shield)")
            .UseCommand("mit.party.divine_veil")
            .RetryUntilWindowEnd()
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5", "p5_9964_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5 无尽顿悟（Magical/Raidwide/Lethal）· 神圣幕帘群盾", "[ST] P5 Morn Afah (Magical Raidwide / Lethal) - Divine Veil (party shield)")
            .UseCommand("mit.party.divine_veil")
            .RetryUntilWindowEnd()
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5", "p5_9964_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5 无尽顿悟（Magical/Raidwide/Lethal）· 神圣幕帘群盾", "[ST] P5 Morn Afah (Magical Raidwide / Lethal) - Divine Veil (party shield)")
            .UseCommand("mit.party.divine_veil")
            .RetryUntilWindowEnd()
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5", "p5_9964_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5 无尽顿悟（Magical/Raidwide/Lethal）· 武装戍卫15%团减", "[MT] P5 Morn Afah (Magical Raidwide / Lethal) - Passage of Arms (party 15% mit)")
            .UseCommand("mit.party.passage_of_arms")
            .RetryUntilWindowEnd()
            .Confirm("passage-of-arms", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5", "p5_9964_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5 无尽顿悟（Magical/Raidwide/Lethal）· 武装戍卫15%团减", "[MT] P5 Morn Afah (Magical Raidwide / Lethal) - Passage of Arms (party 15% mit)")
            .UseCommand("mit.party.passage_of_arms")
            .RetryUntilWindowEnd()
            .Confirm("passage-of-arms", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5", "p5_9964_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5 无尽顿悟（Magical/Raidwide/Lethal）· 武装戍卫15%团减", "[ST] P5 Morn Afah (Magical Raidwide / Lethal) - Passage of Arms (party 15% mit)")
            .UseCommand("mit.party.passage_of_arms")
            .RetryUntilWindowEnd()
            .Confirm("passage-of-arms", timeoutMs: 4000, phaseBound: true);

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
            .Note("[MT] P5 死亡轮回（Magical/TankBuster/Lethal）· 预警大减 [可选坦克无敌单吃AM#2 / optional invuln (FFLogs 100%)]", "[MT] P5 Akh Morn (Magical TankBuster / Lethal) - Sentinel (major personal mit) [可选坦克无敌单吃AM#2 / optional invuln (FFLogs 100%)]")
            .UseCommand("mit.self.sentinel")
            .RetryUntilWindowEnd()
            .Confirm("sentinel", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5", "p5_9962_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5 死亡轮回（Magical/TankBuster/Lethal）· 预警大减 [可选坦克无敌单吃AM#2 / optional invuln (FFLogs 100%)]", "[ST] P5 Akh Morn (Magical TankBuster / Lethal) - Sentinel (major personal mit) [可选坦克无敌单吃AM#2 / optional invuln (FFLogs 100%)]")
            .UseCommand("mit.self.sentinel")
            .RetryUntilWindowEnd()
            .Confirm("sentinel", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5", "p5_9962_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5 死亡轮回（Magical/TankBuster/Lethal）· 盾阵（70级同步）", "[MT] P5 Akh Morn (Magical TankBuster / Lethal) - Sheltron (Lv70 synced)")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p5", "p5_9962_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5 死亡轮回（Magical/TankBuster/Lethal）· 盾阵（70级同步）", "[ST] P5 Akh Morn (Magical TankBuster / Lethal) - Sheltron (Lv70 synced)")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p5", "p5_9962_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5 死亡轮回（Magical/TankBuster/Lethal）· 盾阵（70级同步） [可选坦克无敌单吃AM#2 / optional invuln (FFLogs 100%)]", "[MT] P5 Akh Morn (Magical TankBuster / Lethal) - Sheltron (Lv70 synced) [可选坦克无敌单吃AM#2 / optional invuln (FFLogs 100%)]")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p5", "p5_9962_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5 死亡轮回（Magical/TankBuster/Lethal）· 盾阵（70级同步） [可选坦克无敌单吃AM#2 / optional invuln (FFLogs 100%)]", "[ST] P5 Akh Morn (Magical TankBuster / Lethal) - Sheltron (Lv70 synced) [可选坦克无敌单吃AM#2 / optional invuln (FFLogs 100%)]")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p5", "p5_9962_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5 死亡轮回（Magical/TankBuster/High）· 盾阵（70级同步） [可选坦克无敌单吃AM#3 / optional invuln (FFLogs 100%)]", "[MT] P5 Akh Morn (Magical TankBuster / High) - Sheltron (Lv70 synced) [可选坦克无敌单吃AM#3 / optional invuln (FFLogs 100%)]")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p5", "p5_9962_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5 死亡轮回（Magical/TankBuster/High）· 盾阵（70级同步） [可选坦克无敌单吃AM#3 / optional invuln (FFLogs 100%)]", "[ST] P5 Akh Morn (Magical TankBuster / High) - Sheltron (Lv70 synced) [可选坦克无敌单吃AM#3 / optional invuln (FFLogs 100%)]")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p5", "p5_9962_4", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5 死亡轮回（Magical/TankBuster/Low）· 盾阵（70级同步）", "[MT] P5 Akh Morn (Magical TankBuster / Low) - Sheltron (Lv70 synced)")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p5", "p5_9962_4", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5 死亡轮回（Magical/TankBuster/Low）· 盾阵（70级同步）", "[ST] P5 Akh Morn (Magical TankBuster / Low) - Sheltron (Lv70 synced)")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p5", "p5_9962_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5 死亡轮回 · 干预支援搭档（Lv62）", "[MT] P5 Akh Morn - Intervention on co-tank (Lv62)")
            .UseCommand("mit.ally.intervention", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p5", "p5_9962_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5 死亡轮回 · 干预支援搭档（Lv62）", "[ST] P5 Akh Morn - Intervention on co-tank (Lv62)")
            .UseCommand("mit.ally.intervention", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p5", "p5_9962_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5 死亡轮回 · 干预支援搭档（Lv62）", "[MT] P5 Akh Morn - Intervention on co-tank (Lv62)")
            .UseCommand("mit.ally.intervention", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p5", "p5_9962_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5 死亡轮回 · 干预支援搭档（Lv62）", "[ST] P5 Akh Morn - Intervention on co-tank (Lv62)")
            .UseCommand("mit.ally.intervention", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p5", "p5_9962_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5 死亡轮回 · 干预支援搭档（Lv62）", "[MT] P5 Akh Morn - Intervention on co-tank (Lv62)")
            .UseCommand("mit.ally.intervention", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p5", "p5_9962_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5 死亡轮回 · 干预支援搭档（Lv62）", "[ST] P5 Akh Morn - Intervention on co-tank (Lv62)")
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
