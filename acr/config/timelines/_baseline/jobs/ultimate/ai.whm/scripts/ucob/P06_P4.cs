using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.WhiteMage;

public sealed class P06_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 62442, 77442);
        plan.AllowBurstWindow("p4", 182442, 197442);

        plan.OnMechanic("p4", "p4_9906_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 1500)
            .Note("P4 旋风冲（Physical/Knockback/Medium）· 防击退（FFLogs 78%）", "P4 Twisting Dive (Physical Knockback / Medium) - knockback immunity (FFLogs 78%)")
            .UseCommand("util.anti_kb");

        plan.OnMechanic("p4", "p4_9914_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P4 百万核爆 · 节制10%团减（Lv80+，70级同步不可用）", "[H1] P4 Megaflare - Temperance (Lv80+, unavailable at Lv70 sync)")
            .UseCommand("mit.party.temperance")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4", "p4_9914_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P4 百万核爆 · 全大赦（Lv70）", "[H1] P4 Megaflare - Plenary Indulgence (Lv70)")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4", "p4_9961_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P4 万亿核爆 · 全大赦（Lv70）", "[H1] P4 Teraflare - Plenary Indulgence (Lv70)")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4", "p4_9914_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P4 百万核爆 · 节制10%团减（Lv80+，70级同步不可用）", "[H2] P4 Megaflare - Temperance (Lv80+, unavailable at Lv70 sync)")
            .UseCommand("mit.party.temperance")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4", "p4_9917_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P4 热离子光束 · 全大赦（Lv70）", "[H2] P4 Thermionic Beam - Plenary Indulgence (Lv70)")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4", "p4_9961_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P4 万亿核爆 · 全大赦（Lv70）", "[H2] P4 Teraflare - Plenary Indulgence (Lv70)")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4", "p4_9914_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P4 百万核爆 · 礼仪之铃（Lv90+，70级同步不可用）", "[H1] P4 Megaflare - Liturgy of the Bell (Lv90+, unavailable at Lv70 sync)")
            .Run(TryCastLiturgy);

        plan.OnMechanic("p4", "p4_9897_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P4 死刑 · 水流幕（Lv86+，70级同步不可用）", "[H1] P4 Death Sentence - Aquaveil [target=mt] (Lv86+)")
            .UseCommand("mit.ally.aquaveil", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4", "p4_9897_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P4 死刑 · 水流幕（Lv86+，70级同步不可用）", "[H2] P4 Death Sentence - Aquaveil [target=st] (Lv86+)")
            .UseCommand("mit.ally.aquaveil", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4", "p4_9896_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P4 垂直下落 · 神祝祷（Lv66）", "[H1] P4 Plummet - Divine Benison [target=mt] (Lv66)")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4", "p4_9896_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P4 垂直下落 · 神祝祷（Lv66）", "[H2] P4 Plummet - Divine Benison [target=st] (Lv66)")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4", "p4_9897_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P4 死刑 · 神祝祷（Lv66）", "[H1] P4 Death Sentence - Divine Benison [target=mt] (Lv66)")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4", "p4_9897_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P4 死刑 · 神祝祷（Lv66）", "[H2] P4 Death Sentence - Divine Benison [target=st] (Lv66)")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();
    }

    private static void TryCastLiturgy(in CombatFrame frame, ITimelineJobContext ctx)
    {
        ctx.InvokeCommand("mit.party.liturgy");
    }
}
