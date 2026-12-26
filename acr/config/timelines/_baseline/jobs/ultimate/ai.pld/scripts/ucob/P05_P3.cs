using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.Paladin;

public sealed class P05_P3Script : ITimelineJobScript
{
    private const string OptTankSwap = "tank_swap";
    private const string OptOn = "on";
    private const string CmdProvoke = "util.provoke";
    private const string CmdShirk = "ShirkOtherTank";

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
            .Note("[MT] P3 十亿核爆（Magical/Raidwide/Lethal）· 神圣幕帘群盾", "[MT] P3 Gigaflare (Magical Raidwide / Lethal) - Divine Veil (party shield)")
            .UseCommand("mit.party.divine_veil")
            .RetryUntilWindowEnd()
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_9912_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 天崩地裂（Magical/Raidwide/Lethal）· 神圣幕帘群盾", "[ST] P3 Heavensfall (Magical Raidwide / Lethal) - Divine Veil (party shield)")
            .UseCommand("mit.party.divine_veil")
            .RetryUntilWindowEnd()
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_9942_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 十亿核爆（Magical/Raidwide/Lethal）· 武装戍卫15%团减", "[MT] P3 Gigaflare (Magical Raidwide / Lethal) - Passage of Arms (party 15% mit)")
            .UseCommand("mit.party.passage_of_arms")
            .RetryUntilWindowEnd()
            .Confirm("passage-of-arms", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_9942_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 十亿核爆（Magical/Raidwide/Lethal）· 武装戍卫15%团减", "[ST] P3 Gigaflare (Magical Raidwide / Lethal) - Passage of Arms (party 15% mit)")
            .UseCommand("mit.party.passage_of_arms")
            .RetryUntilWindowEnd()
            .Confirm("passage-of-arms", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_9942_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 十亿核爆（Magical/Raidwide/Lethal）· 武装戍卫15%团减", "[ST] P3 Gigaflare (Magical Raidwide / Lethal) - Passage of Arms (party 15% mit)")
            .UseCommand("mit.party.passage_of_arms")
            .RetryUntilWindowEnd()
            .Confirm("passage-of-arms", timeoutMs: 4000, phaseBound: true);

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
            .Note("[MT] P3 夷为平地（Physical/TankBuster/Lethal）· 预警大减 [可选坦克无敌 / optional invuln (FFLogs 33%)]", "[MT] P3 Flatten (Physical TankBuster / Lethal) - Sentinel (major personal mit) [可选坦克无敌 / optional invuln (FFLogs 33%)]")
            .UseCommand("mit.self.sentinel")
            .RetryUntilWindowEnd()
            .Confirm("sentinel", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_9941_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 夷为平地（Physical/TankBuster/Lethal）· 预警大减 [可选坦克无敌 / optional invuln (FFLogs 33%)]", "[ST] P3 Flatten (Physical TankBuster / Lethal) - Sentinel (major personal mit) [可选坦克无敌 / optional invuln (FFLogs 33%)]")
            .UseCommand("mit.self.sentinel")
            .RetryUntilWindowEnd()
            .Confirm("sentinel", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_9940_5", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 核爆吐息（Magical/TankBuster/High）· 预警大减", "[MT] P3 Flare Breath (Magical TankBuster / High) - Sentinel (major personal mit)")
            .UseCommand("mit.self.sentinel")
            .RetryUntilWindowEnd()
            .Confirm("sentinel", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_9940_5", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 核爆吐息（Magical/TankBuster/High）· 预警大减", "[ST] P3 Flare Breath (Magical TankBuster / High) - Sentinel (major personal mit)")
            .UseCommand("mit.self.sentinel")
            .RetryUntilWindowEnd()
            .Confirm("sentinel", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_9941_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 夷为平地（物理死刑）· 壁垒格挡（Lv52）", "[MT] P3 Flatten (Physical TB) - Bulwark (block rate, Lv52)")
            .UseCommand("mit.self.bulwark")
            .RetryUntilWindowEnd()
            .Confirm("bulwark", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_9941_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 夷为平地（物理死刑）· 壁垒格挡（Lv52）", "[ST] P3 Flatten (Physical TB) - Bulwark (block rate, Lv52)")
            .UseCommand("mit.self.bulwark")
            .RetryUntilWindowEnd()
            .Confirm("bulwark", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_9941_4", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 夷为平地（物理死刑）· 壁垒格挡（Lv52）", "[MT] P3 Flatten (Physical TB) - Bulwark (block rate, Lv52)")
            .UseCommand("mit.self.bulwark")
            .RetryUntilWindowEnd()
            .Confirm("bulwark", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_9941_4", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 夷为平地（物理死刑）· 壁垒格挡（Lv52）", "[ST] P3 Flatten (Physical TB) - Bulwark (block rate, Lv52)")
            .UseCommand("mit.self.bulwark")
            .RetryUntilWindowEnd()
            .Confirm("bulwark", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_9941_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 夷为平地（Physical/TankBuster/Lethal）· 盾阵（70级同步） [可选坦克无敌 / optional invuln (FFLogs 44%)]", "[MT] P3 Flatten (Physical TankBuster / Lethal) - Sheltron (Lv70 synced) [可选坦克无敌 / optional invuln (FFLogs 44%)]")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3", "p3_9941_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 夷为平地（Physical/TankBuster/Lethal）· 盾阵（70级同步） [可选坦克无敌 / optional invuln (FFLogs 44%)]", "[ST] P3 Flatten (Physical TankBuster / Lethal) - Sheltron (Lv70 synced) [可选坦克无敌 / optional invuln (FFLogs 44%)]")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3", "p3_9941_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 夷为平地（Physical/TankBuster/Lethal）· 盾阵（70级同步） [可选坦克无敌 / optional invuln (FFLogs 33%)]", "[MT] P3 Flatten (Physical TankBuster / Lethal) - Sheltron (Lv70 synced) [可选坦克无敌 / optional invuln (FFLogs 33%)]")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3", "p3_9941_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 夷为平地（Physical/TankBuster/Lethal）· 盾阵（70级同步） [可选坦克无敌 / optional invuln (FFLogs 33%)]", "[ST] P3 Flatten (Physical TankBuster / Lethal) - Sheltron (Lv70 synced) [可选坦克无敌 / optional invuln (FFLogs 33%)]")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3", "p3_9940_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 核爆吐息（Magical/TankBuster/High）· 盾阵（70级同步）", "[MT] P3 Flare Breath (Magical TankBuster / High) - Sheltron (Lv70 synced)")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3", "p3_9940_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 核爆吐息（Magical/TankBuster/High）· 盾阵（70级同步）", "[ST] P3 Flare Breath (Magical TankBuster / High) - Sheltron (Lv70 synced)")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3", "p3_9941_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 夷为平地（Physical/TankBuster/Lethal）· 盾阵（70级同步）", "[MT] P3 Flatten (Physical TankBuster / Lethal) - Sheltron (Lv70 synced)")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3", "p3_9941_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 夷为平地（Physical/TankBuster/Lethal）· 盾阵（70级同步）", "[ST] P3 Flatten (Physical TankBuster / Lethal) - Sheltron (Lv70 synced)")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3", "p3_9940_5", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 核爆吐息（Magical/TankBuster/High）· 盾阵（70级同步）", "[MT] P3 Flare Breath (Magical TankBuster / High) - Sheltron (Lv70 synced)")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3", "p3_9940_5", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 核爆吐息（Magical/TankBuster/High）· 盾阵（70级同步）", "[ST] P3 Flare Breath (Magical TankBuster / High) - Sheltron (Lv70 synced)")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3", "p3_9941_4", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 夷为平地（Physical/TankBuster/Lethal）· 盾阵（70级同步）", "[MT] P3 Flatten (Physical TankBuster / Lethal) - Sheltron (Lv70 synced)")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3", "p3_9941_4", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 夷为平地（Physical/TankBuster/Lethal）· 盾阵（70级同步）", "[ST] P3 Flatten (Physical TankBuster / Lethal) - Sheltron (Lv70 synced)")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3", "p3_9941_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 夷为平地 · 干预支援搭档（Lv62）", "[MT] P3 Flatten - Intervention on co-tank (Lv62)")
            .UseCommand("mit.ally.intervention", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3", "p3_9941_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 夷为平地 · 干预支援搭档（Lv62）", "[ST] P3 Flatten - Intervention on co-tank (Lv62)")
            .UseCommand("mit.ally.intervention", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3", "p3_9941_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 夷为平地 · 干预支援搭档（Lv62）", "[MT] P3 Flatten - Intervention on co-tank (Lv62)")
            .UseCommand("mit.ally.intervention", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3", "p3_9941_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 夷为平地 · 干预支援搭档（Lv62）", "[ST] P3 Flatten - Intervention on co-tank (Lv62)")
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
