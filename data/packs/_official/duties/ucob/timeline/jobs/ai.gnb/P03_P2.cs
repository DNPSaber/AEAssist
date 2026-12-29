using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.Gunbreaker;

public sealed class P03_P2Script : ITimelineJobScript
{
    private const string OptTankSwap = "tank_swap";
    private const string OptOn = "on";
    private const string CmdProvoke = "util.provoke";
    private const string CmdShirk = "ShirkOtherTank";

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 0, 4_355);
        plan.AllowBurstWindow("p2", 49_355, 57_355);
        plan.AllowBurstWindow("p2", 109_355, 124_355);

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
            .Note("[MT] P2 烈火球（魔法AOE）· 光之心（Lv64）", "[MT] P2 Fireball (Magical AoE) - Heart of Light (Lv64)")
            .UseCommand("mit.party.heart_of_light")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-light", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2", "p2_9909_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 巴哈姆特之爪（Physical/TankBuster/High）· 星云大减", "[MT] P2 Bahamut's Claw (Physical TankBuster / High) - Nebula (major personal mit)")
            .UseCommand("mit.self.nebula")
            .RetryUntilWindowEnd()
            .Confirm("nebula", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2", "p2_9909_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 巴哈姆特之爪（Physical/TankBuster/High）· 星云大减", "[ST] P2 Bahamut's Claw (Physical TankBuster / High) - Nebula (major personal mit)")
            .UseCommand("mit.self.nebula")
            .RetryUntilWindowEnd()
            .Confirm("nebula", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2", "p2_9910_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 凶鸟尖喙（物理死刑）· 伪装（Lv6）", "[MT] P2 Ravensbeak (Physical TB) - Camouflage (parry & mit, Lv6)")
            .UseCommand("mit.self.camouflage")
            .RetryUntilWindowEnd()
            .Confirm("camouflage", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2", "p2_9910_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 凶鸟尖喙（物理死刑）· 伪装（Lv6）", "[ST] P2 Ravensbeak (Physical TB) - Camouflage (parry & mit, Lv6)")
            .UseCommand("mit.self.camouflage")
            .RetryUntilWindowEnd()
            .Confirm("camouflage", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2", "p2_9909_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 巴哈姆特之爪 · 极光缓回（Lv45）", "[MT] P2 Bahamut's Claw - Aurora (regen, Lv45)")
            .UseCommand("mit.self.aurora")
            .RetryUntilWindowEnd()
            .Confirm("aurora", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2", "p2_9909_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 巴哈姆特之爪 · 极光缓回（Lv45）", "[ST] P2 Bahamut's Claw - Aurora (regen, Lv45)")
            .UseCommand("mit.self.aurora")
            .RetryUntilWindowEnd()
            .Confirm("aurora", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2", "p2_9909_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 巴哈姆特之爪 · 石之心（70级同步）", "[MT] P2 Bahamut's Claw - Heart of Stone / Corundum (Lv70 synced)")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2", "p2_9909_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 巴哈姆特之爪 · 石之心（70级同步）", "[ST] P2 Bahamut's Claw - Heart of Stone / Corundum (Lv70 synced)")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2", "p2_9910_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 凶鸟尖喙 · 石之心（70级同步）", "[MT] P2 Ravensbeak - Heart of Stone / Corundum (Lv70 synced)")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2", "p2_9910_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 凶鸟尖喙 · 石之心（70级同步）", "[ST] P2 Ravensbeak - Heart of Stone / Corundum (Lv70 synced)")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2", "p2_9909_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 巴哈姆特之爪 · 石之心支援搭档（Lv68）", "[MT] P2 Bahamut's Claw - Heart of Stone / Corundum on co-tank (Lv68)")
            .UseCommand("mit.ally.heart_of_corundum", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2", "p2_9909_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 巴哈姆特之爪 · 石之心支援搭档（Lv68）", "[ST] P2 Bahamut's Claw - Heart of Stone / Corundum on co-tank (Lv68)")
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
