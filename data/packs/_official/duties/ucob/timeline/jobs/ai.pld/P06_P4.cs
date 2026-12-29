using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.Paladin;

public sealed class P06_P4Script : ITimelineJobScript
{
    private const string OptTankSwap = "tank_swap";
    private const string OptOn = "on";
    private const string CmdProvoke = "util.provoke";
    private const string CmdShirk = "ShirkOtherTank";

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 62442, 77442);
        plan.AllowBurstWindow("p4", 182442, 197442);

        plan.OnMechanic("p4", "p4_9906_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 1500)
            .Note("P4 旋风冲（Physical/Knockback/Medium）· 防击退（FFLogs 78%）", "P4 Twisting Dive (Physical Knockback / Medium) - knockback immunity (FFLogs 78%)")
            .UseCommand("util.anti_kb");

        plan.OnMechanic("p4", "p4_9897_1", TimelineAnchor.Impact, leadMs: 2400, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P4 死刑 · 换T挑衅（受 tank_swap 控制）", "[ST] P4 Death Sentence - Swap Provoke (gated by tank_swap)")
            .Run(TryProvokeForSwap);

        plan.OnMechanic("p4", "p4_9910_1", TimelineAnchor.Impact, leadMs: 2300, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P4 凶鸟尖喙 · 换T挑衅（受 tank_swap 控制）", "[MT] P4 Ravensbeak - Swap Provoke (gated by tank_swap)")
            .Run(TryProvokeForSwap);

        plan.OnMechanic("p4", "p4_9914_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P4 百万核爆（Magical/Raidwide/Lethal）· 雪仇团减", "[MT] P4 Megaflare (Magical Raidwide / Lethal) - Reprisal (party mit)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4", "p4_9917_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P4 热离子光束（Magical/Raidwide/High）· 雪仇团减", "[ST] P4 Thermionic Beam (Magical Raidwide / High) - Reprisal (party mit)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4", "p4_9961_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P4 万亿核爆（Magical/Raidwide/Lethal）· 雪仇团减", "[ST] P4 Teraflare (Magical Raidwide / Lethal) - Reprisal (party mit)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4", "p4_9950_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P4 百万核爆（Magical/Raidwide/Lethal）· 神圣幕帘群盾", "[MT] P4 Megaflare (Magical Raidwide / Lethal) - Divine Veil (party shield)")
            .UseCommand("mit.party.divine_veil")
            .RetryUntilWindowEnd()
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4", "p4_9961_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P4 万亿核爆（Magical/Raidwide/Lethal）· 神圣幕帘群盾", "[MT] P4 Teraflare (Magical Raidwide / Lethal) - Divine Veil (party shield)")
            .UseCommand("mit.party.divine_veil")
            .RetryUntilWindowEnd()
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4", "p4_9914_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P4 百万核爆（Magical/Raidwide/Lethal）· 神圣幕帘群盾", "[ST] P4 Megaflare (Magical Raidwide / Lethal) - Divine Veil (party shield)")
            .UseCommand("mit.party.divine_veil")
            .RetryUntilWindowEnd()
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4", "p4_9950_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P4 百万核爆（Magical/Raidwide/Lethal）· 武装戍卫15%团减", "[MT] P4 Megaflare (Magical Raidwide / Lethal) - Passage of Arms (party 15% mit)")
            .UseCommand("mit.party.passage_of_arms")
            .RetryUntilWindowEnd()
            .Confirm("passage-of-arms", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4", "p4_9914_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P4 百万核爆（Magical/Raidwide/Lethal）· 武装戍卫15%团减", "[ST] P4 Megaflare (Magical Raidwide / Lethal) - Passage of Arms (party 15% mit)")
            .UseCommand("mit.party.passage_of_arms")
            .RetryUntilWindowEnd()
            .Confirm("passage-of-arms", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4", "p4_9897_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P4 死刑（Physical/TankBuster/Lethal）· 铁壁20%减伤", "[MT] P4 Death Sentence (Physical TankBuster / Lethal) - Rampart (20% personal mit)")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4", "p4_9897_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P4 死刑（Physical/TankBuster/Lethal）· 铁壁20%减伤", "[ST] P4 Death Sentence (Physical TankBuster / Lethal) - Rampart (20% personal mit)")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4", "p4_9896_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P4 垂直下落（Physical/TankBuster/Medium）· 预警大减", "[MT] P4 Plummet (Physical TankBuster / Medium) - Sentinel (major personal mit)")
            .UseCommand("mit.self.sentinel")
            .RetryUntilWindowEnd()
            .Confirm("sentinel", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4", "p4_9896_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P4 垂直下落（Physical/TankBuster/Medium）· 预警大减", "[ST] P4 Plummet (Physical TankBuster / Medium) - Sentinel (major personal mit)")
            .UseCommand("mit.self.sentinel")
            .RetryUntilWindowEnd()
            .Confirm("sentinel", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4", "p4_9897_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P4 死刑（物理死刑）· 壁垒格挡（Lv52）", "[MT] P4 Death Sentence (Physical TB) - Bulwark (block rate, Lv52)")
            .UseCommand("mit.self.bulwark")
            .RetryUntilWindowEnd()
            .Confirm("bulwark", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4", "p4_9897_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P4 死刑（物理死刑）· 壁垒格挡（Lv52）", "[ST] P4 Death Sentence (Physical TB) - Bulwark (block rate, Lv52)")
            .UseCommand("mit.self.bulwark")
            .RetryUntilWindowEnd()
            .Confirm("bulwark", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4", "p4_9896_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P4 垂直下落（Physical/TankBuster/Medium）· 盾阵（70级同步）", "[MT] P4 Plummet (Physical TankBuster / Medium) - Sheltron (Lv70 synced)")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4", "p4_9896_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P4 垂直下落（Physical/TankBuster/Medium）· 盾阵（70级同步）", "[ST] P4 Plummet (Physical TankBuster / Medium) - Sheltron (Lv70 synced)")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4", "p4_9897_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P4 死刑（Physical/TankBuster/Lethal）· 盾阵（70级同步）", "[MT] P4 Death Sentence (Physical TankBuster / Lethal) - Sheltron (Lv70 synced)")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4", "p4_9897_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P4 死刑（Physical/TankBuster/Lethal）· 盾阵（70级同步）", "[ST] P4 Death Sentence (Physical TankBuster / Lethal) - Sheltron (Lv70 synced)")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4", "p4_9897_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P4 死刑 · 干预支援搭档（Lv62）", "[MT] P4 Death Sentence - Intervention on co-tank (Lv62)")
            .UseCommand("mit.ally.intervention", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4", "p4_9897_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P4 死刑 · 干预支援搭档（Lv62）", "[ST] P4 Death Sentence - Intervention on co-tank (Lv62)")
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
}
