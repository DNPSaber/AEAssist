using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.Gunbreaker;

public sealed class P07_P5Script : ITimelineJobScript
{
    private const string OptTankSwap = "tank_swap";
    private const string OptOn = "on";
    private const string CmdProvoke = "util.provoke";
    private const string CmdShirk = "ShirkOtherTank";

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 10_606, 18_606);
        plan.AllowBurstWindow("p5", 70_606, 85_606);
        plan.AllowBurstWindow("p5", 130_606, 138_606);
        plan.AllowBurstWindow("p5", 190_606, 205_606);
        plan.AllowBurstWindow("p5", 250_606, 258_606);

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
            .Note("[MT] P5 无尽顿悟（魔法AOE）· 光之心（Lv64）", "[MT] P5 Morn Afah (Magical AoE) - Heart of Light (Lv64)")
            .UseCommand("mit.party.heart_of_light")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-light", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5", "p5_9964_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5 无尽顿悟（魔法AOE）· 光之心（Lv64）", "[ST] P5 Morn Afah (Magical AoE) - Heart of Light (Lv64)")
            .UseCommand("mit.party.heart_of_light")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-light", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5", "p5_9964_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5 无尽顿悟（魔法AOE）· 光之心（Lv64）", "[ST] P5 Morn Afah (Magical AoE) - Heart of Light (Lv64)")
            .UseCommand("mit.party.heart_of_light")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-light", timeoutMs: 4000, phaseBound: true);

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
            .Note("[MT] P5 死亡轮回（Magical/TankBuster/Lethal）· 星云大减 [可选坦克无敌单吃AM#2 / optional invuln (FFLogs 100%)]", "[MT] P5 Akh Morn (Magical TankBuster / Lethal) - Nebula (major personal mit) [可选坦克无敌单吃AM#2 / optional invuln (FFLogs 100%)]")
            .UseCommand("mit.self.nebula")
            .RetryUntilWindowEnd()
            .Confirm("nebula", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5", "p5_9962_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5 死亡轮回（Magical/TankBuster/Lethal）· 星云大减 [可选坦克无敌单吃AM#2 / optional invuln (FFLogs 100%)]", "[ST] P5 Akh Morn (Magical TankBuster / Lethal) - Nebula (major personal mit) [可选坦克无敌单吃AM#2 / optional invuln (FFLogs 100%)]")
            .UseCommand("mit.self.nebula")
            .RetryUntilWindowEnd()
            .Confirm("nebula", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5", "p5_9962_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5 死亡轮回 · 极光缓回（Lv45）", "[MT] P5 Akh Morn - Aurora (regen, Lv45)")
            .UseCommand("mit.self.aurora")
            .RetryUntilWindowEnd()
            .Confirm("aurora", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5", "p5_9962_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5 死亡轮回 · 极光缓回（Lv45）", "[ST] P5 Akh Morn - Aurora (regen, Lv45)")
            .UseCommand("mit.self.aurora")
            .RetryUntilWindowEnd()
            .Confirm("aurora", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5", "p5_9962_4", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5 死亡轮回 · 极光缓回（Lv45）", "[MT] P5 Akh Morn - Aurora (regen, Lv45)")
            .UseCommand("mit.self.aurora")
            .RetryUntilWindowEnd()
            .Confirm("aurora", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5", "p5_9962_4", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5 死亡轮回 · 极光缓回（Lv45）", "[ST] P5 Akh Morn - Aurora (regen, Lv45)")
            .UseCommand("mit.self.aurora")
            .RetryUntilWindowEnd()
            .Confirm("aurora", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5", "p5_9962_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5 死亡轮回 · 石之心（70级同步）", "[MT] P5 Akh Morn - Heart of Stone / Corundum (Lv70 synced)")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5", "p5_9962_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5 死亡轮回 · 石之心（70级同步）", "[ST] P5 Akh Morn - Heart of Stone / Corundum (Lv70 synced)")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5", "p5_9962_4", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5 死亡轮回 · 石之心（70级同步）", "[MT] P5 Akh Morn - Heart of Stone / Corundum (Lv70 synced)")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5", "p5_9962_4", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5 死亡轮回 · 石之心（70级同步）", "[ST] P5 Akh Morn - Heart of Stone / Corundum (Lv70 synced)")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5", "p5_9962_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5 死亡轮回 · 石之心支援搭档（Lv68）", "[MT] P5 Akh Morn - Heart of Stone / Corundum on co-tank (Lv68)")
            .UseCommand("mit.ally.heart_of_corundum", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p5", "p5_9962_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5 死亡轮回 · 石之心支援搭档（Lv68）", "[ST] P5 Akh Morn - Heart of Stone / Corundum on co-tank (Lv68)")
            .UseCommand("mit.ally.heart_of_corundum", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p5", "p5_9962_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5 死亡轮回 · 石之心支援搭档（Lv68）", "[MT] P5 Akh Morn - Heart of Stone / Corundum on co-tank (Lv68)")
            .UseCommand("mit.ally.heart_of_corundum", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p5", "p5_9962_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5 死亡轮回 · 石之心支援搭档（Lv68）", "[ST] P5 Akh Morn - Heart of Stone / Corundum on co-tank (Lv68)")
            .UseCommand("mit.ally.heart_of_corundum", "target", TimelineValue.FromUtf8String("cotank"))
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
