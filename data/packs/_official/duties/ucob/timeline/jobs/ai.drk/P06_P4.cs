using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.DarkKnight;

public sealed class P06_P4Script : ITimelineJobScript
{
    private const string OptTankSwap = "tank_swap";
    private const string OptOn = "on";
    private const string CmdProvoke = "util.provoke";
    private const string CmdShirk = "ShirkOtherTank";

    private static readonly ActionCatalogKey TbnKey = new("the-blackest-night");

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
            .Note("[MT] P4 百万核爆（魔法AOE）· 暗黑布道（Lv76+，70级同步不可用）", "[MT] P4 Megaflare (Magical AoE) - Dark Missionary (Lv76+, unavailable at Lv70 sync)")
            .UseCommand("mit.party.dark_missionary")
            .RetryUntilWindowEnd()
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4", "p4_9961_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P4 万亿核爆（魔法AOE）· 暗黑布道（Lv76+，70级同步不可用）", "[MT] P4 Teraflare (Magical AoE) - Dark Missionary (Lv76+, unavailable at Lv70 sync)")
            .UseCommand("mit.party.dark_missionary")
            .RetryUntilWindowEnd()
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4", "p4_9914_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P4 百万核爆（魔法AOE）· 暗黑布道（Lv76+，70级同步不可用）", "[ST] P4 Megaflare (Magical AoE) - Dark Missionary (Lv76+, unavailable at Lv70 sync)")
            .UseCommand("mit.party.dark_missionary")
            .RetryUntilWindowEnd()
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);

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
            .Note("[MT] P4 垂直下落（Physical/TankBuster/Medium）· 暗影墙大减", "[MT] P4 Plummet (Physical TankBuster / Medium) - Shadow Wall (major personal mit)")
            .UseCommand("mit.self.shadow_wall")
            .RetryUntilWindowEnd()
            .Confirm("shadow-wall", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4", "p4_9896_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P4 垂直下落（Physical/TankBuster/Medium）· 暗影墙大减", "[ST] P4 Plummet (Physical TankBuster / Medium) - Shadow Wall (major personal mit)")
            .UseCommand("mit.self.shadow_wall")
            .RetryUntilWindowEnd()
            .Confirm("shadow-wall", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4", "p4_9901_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P4 液体地狱（魔法）· 弃明投暗", "[MT] P4 Liquid Hell (Magical) - Dark Mind (magic mit)")
            .UseCommand("mit.self.dark_mind")
            .RetryUntilWindowEnd()
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4", "p4_9901_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P4 液体地狱（魔法）· 弃明投暗", "[ST] P4 Liquid Hell (Magical) - Dark Mind (magic mit)")
            .UseCommand("mit.self.dark_mind")
            .RetryUntilWindowEnd()
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4", "p4_9897_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P4 死刑 · 献奉（Lv82+，70级同步不可用）", "[MT] P4 Death Sentence - Oblation (Lv82+, unavailable at Lv70 sync)")
            .UseCommand("mit.self.oblation")
            .RetryUntilWindowEnd()
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4", "p4_9897_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P4 死刑 · 献奉（Lv82+，70级同步不可用）", "[ST] P4 Death Sentence - Oblation (Lv82+, unavailable at Lv70 sync)")
            .UseCommand("mit.self.oblation")
            .RetryUntilWindowEnd()
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4", "p4_9896_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P4 垂直下落 · 至黑之夜（轮询MP>=3000，Lv70）", "[MT] P4 Plummet - The Blackest Night (poll MP>=3000, Lv70)")
            .Poll(TryBlackestNight);

        plan.OnMechanic("p4", "p4_9896_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P4 垂直下落 · 至黑之夜（轮询MP>=3000，Lv70）", "[ST] P4 Plummet - The Blackest Night (poll MP>=3000, Lv70)")
            .Poll(TryBlackestNight);

        plan.OnMechanic("p4", "p4_9897_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P4 死刑 · 至黑之夜（轮询MP>=3000，Lv70）", "[MT] P4 Death Sentence - The Blackest Night (poll MP>=3000, Lv70)")
            .Poll(TryBlackestNight);

        plan.OnMechanic("p4", "p4_9897_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P4 死刑 · 至黑之夜（轮询MP>=3000，Lv70）", "[ST] P4 Death Sentence - The Blackest Night (poll MP>=3000, Lv70)")
            .Poll(TryBlackestNight);

        plan.OnMechanic("p4", "p4_9897_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P4 死刑 · 至黑之夜支援搭档（Lv70）", "[MT] P4 Death Sentence - The Blackest Night on co-tank (Lv70)")
            .Run(TryTbnCoTank);

        plan.OnMechanic("p4", "p4_9897_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P4 死刑 · 至黑之夜支援搭档（Lv70）", "[ST] P4 Death Sentence - The Blackest Night on co-tank (Lv70)")
            .Run(TryTbnCoTank);
    }

    private static void TryProvokeForSwap(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (ctx.GetOptionEquals(OptTankSwap, OptOn))
        {
            ctx.InvokeCommand(CmdProvoke);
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
