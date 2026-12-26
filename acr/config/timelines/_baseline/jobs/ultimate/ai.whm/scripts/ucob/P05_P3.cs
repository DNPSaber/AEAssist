using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.WhiteMage;

public sealed class P05_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 92347, 100976);
        plan.AllowBurstWindow("p3", 212347, 218923);

        plan.OnMechanic("p3", "p3_9942_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P3 十亿核爆 · 节制10%团减（Lv80+，70级同步不可用）", "[H1] P3 Gigaflare - Temperance (Lv80+, unavailable at Lv70 sync)")
            .UseCommand("mit.party.temperance")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3", "p3_9942_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P3 十亿核爆 · 节制10%团减（Lv80+，70级同步不可用）", "[H1] P3 Gigaflare - Temperance (Lv80+, unavailable at Lv70 sync)")
            .UseCommand("mit.party.temperance")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3", "p3_9942_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P3 十亿核爆 · 全大赦（Lv70）", "[H1] P3 Gigaflare - Plenary Indulgence (Lv70)")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3", "p3_9912_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P3 天崩地裂 · 全大赦（Lv70）", "[H1] P3 Heavensfall - Plenary Indulgence (Lv70)")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3", "p3_9942_4", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P3 十亿核爆 · 全大赦（Lv70）", "[H1] P3 Gigaflare - Plenary Indulgence (Lv70)")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3", "p3_9942_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P3 十亿核爆 · 节制10%团减（Lv80+，70级同步不可用）", "[H2] P3 Gigaflare - Temperance (Lv80+, unavailable at Lv70 sync)")
            .UseCommand("mit.party.temperance")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3", "p3_9942_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P3 十亿核爆 · 节制10%团减（Lv80+，70级同步不可用）", "[H2] P3 Gigaflare - Temperance (Lv80+, unavailable at Lv70 sync)")
            .UseCommand("mit.party.temperance")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3", "p3_9942_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P3 十亿核爆 · 全大赦（Lv70）", "[H2] P3 Gigaflare - Plenary Indulgence (Lv70)")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3", "p3_9942_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P3 十亿核爆 · 全大赦（Lv70）", "[H2] P3 Gigaflare - Plenary Indulgence (Lv70)")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3", "p3_9912_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P3 天崩地裂 · 礼仪之铃（Lv90+，70级同步不可用）", "[H1] P3 Heavensfall - Liturgy of the Bell (Lv90+, unavailable at Lv70 sync)")
            .Run(TryCastLiturgy);

        plan.OnMechanic("p3", "p3_9941_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P3 夷为平地 · 水流幕（Lv86+，70级同步不可用）", "[H1] P3 Flatten - Aquaveil [target=mt] (Lv86+)")
            .UseCommand("mit.ally.aquaveil", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3", "p3_9941_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P3 夷为平地 · 水流幕（Lv86+，70级同步不可用）", "[H2] P3 Flatten - Aquaveil [target=st] (Lv86+)")
            .UseCommand("mit.ally.aquaveil", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3", "p3_9941_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P3 夷为平地 · 水流幕（Lv86+，70级同步不可用）", "[H1] P3 Flatten - Aquaveil [target=mt] (Lv86+)")
            .UseCommand("mit.ally.aquaveil", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3", "p3_9941_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P3 夷为平地 · 水流幕（Lv86+，70级同步不可用）", "[H2] P3 Flatten - Aquaveil [target=st] (Lv86+)")
            .UseCommand("mit.ally.aquaveil", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3", "p3_9941_4", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P3 夷为平地 · 水流幕（Lv86+，70级同步不可用）", "[H1] P3 Flatten - Aquaveil [target=mt] (Lv86+)")
            .UseCommand("mit.ally.aquaveil", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3", "p3_9941_4", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P3 夷为平地 · 水流幕（Lv86+，70级同步不可用）", "[H2] P3 Flatten - Aquaveil [target=st] (Lv86+)")
            .UseCommand("mit.ally.aquaveil", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3", "p3_9941_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P3 夷为平地 · 神祝祷（Lv66）", "[H1] P3 Flatten - Divine Benison [target=mt] (Lv66)")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3", "p3_9941_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P3 夷为平地 · 神祝祷（Lv66）", "[H2] P3 Flatten - Divine Benison [target=st] (Lv66)")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3", "p3_9941_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P3 夷为平地 · 神祝祷（Lv66）", "[H1] P3 Flatten - Divine Benison [target=mt] (Lv66)")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3", "p3_9941_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P3 夷为平地 · 神祝祷（Lv66）", "[H2] P3 Flatten - Divine Benison [target=st] (Lv66)")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3", "p3_9940_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P3 核爆吐息 · 神祝祷（Lv66）", "[H1] P3 Flare Breath - Divine Benison [target=mt] (Lv66)")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3", "p3_9940_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P3 核爆吐息 · 神祝祷（Lv66）", "[H2] P3 Flare Breath - Divine Benison [target=st] (Lv66)")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3", "p3_9941_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P3 夷为平地 · 神祝祷（Lv66）", "[H1] P3 Flatten - Divine Benison [target=mt] (Lv66)")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3", "p3_9941_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P3 夷为平地 · 神祝祷（Lv66）", "[H2] P3 Flatten - Divine Benison [target=st] (Lv66)")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3", "p3_9941_4", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P3 夷为平地 · 神祝祷（Lv66）", "[H1] P3 Flatten - Divine Benison [target=mt] (Lv66)")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3", "p3_9941_4", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P3 夷为平地 · 神祝祷（Lv66）", "[H2] P3 Flatten - Divine Benison [target=st] (Lv66)")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();
    }

    private static void TryCastLiturgy(in CombatFrame frame, ITimelineJobContext ctx)
    {
        ctx.InvokeCommand("mit.party.liturgy");
    }
}
