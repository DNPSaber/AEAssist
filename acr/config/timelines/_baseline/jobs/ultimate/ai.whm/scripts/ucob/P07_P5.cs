using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.WhiteMage;

public sealed class P07_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 70606, 85606);
        plan.AllowBurstWindow("p5", 190606, 205606);

        plan.OnMechanic("p5", "p5_9964_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P5 无尽顿悟 · 节制10%团减（Lv80+，70级同步不可用）", "[H1] P5 Morn Afah - Temperance (Lv80+, unavailable at Lv70 sync)")
            .UseCommand("mit.party.temperance")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p5", "p5_9964_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P5 无尽顿悟 · 全大赦（Lv70）", "[H1] P5 Morn Afah - Plenary Indulgence (Lv70)")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p5", "p5_9964_4", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P5 无尽顿悟 · 全大赦（Lv70）", "[H1] P5 Morn Afah - Plenary Indulgence (Lv70)")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p5", "p5_9964_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P5 无尽顿悟 · 节制10%团减（Lv80+，70级同步不可用）", "[H2] P5 Morn Afah - Temperance (Lv80+, unavailable at Lv70 sync)")
            .UseCommand("mit.party.temperance")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p5", "p5_9964_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P5 无尽顿悟 · 节制10%团减（Lv80+，70级同步不可用）", "[H2] P5 Morn Afah - Temperance (Lv80+, unavailable at Lv70 sync)")
            .UseCommand("mit.party.temperance")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p5", "p5_9964_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P5 无尽顿悟 · 全大赦（Lv70）", "[H2] P5 Morn Afah - Plenary Indulgence (Lv70)")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p5", "p5_9964_4", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P5 无尽顿悟 · 全大赦（Lv70）", "[H2] P5 Morn Afah - Plenary Indulgence (Lv70)")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p5", "p5_9964_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P5 无尽顿悟 · 礼仪之铃（Lv90+，70级同步不可用）", "[H1] P5 Morn Afah - Liturgy of the Bell (Lv90+, unavailable at Lv70 sync)")
            .Run(TryCastLiturgy);

        plan.OnMechanic("p5", "p5_9962_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P5 死亡轮回 · 水流幕（Lv86+，70级同步不可用）", "[H1] P5 Akh Morn - Aquaveil [target=mt] (Lv86+)")
            .UseCommand("mit.ally.aquaveil", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p5", "p5_9962_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P5 死亡轮回 · 水流幕（Lv86+，70级同步不可用）", "[H2] P5 Akh Morn - Aquaveil [target=st] (Lv86+)")
            .UseCommand("mit.ally.aquaveil", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p5", "p5_9962_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P5 死亡轮回 · 水流幕（Lv86+，70级同步不可用）", "[H1] P5 Akh Morn - Aquaveil [target=mt] (Lv86+)")
            .UseCommand("mit.ally.aquaveil", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p5", "p5_9962_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P5 死亡轮回 · 水流幕（Lv86+，70级同步不可用）", "[H2] P5 Akh Morn - Aquaveil [target=st] (Lv86+)")
            .UseCommand("mit.ally.aquaveil", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p5", "p5_9962_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P5 死亡轮回 · 神祝祷（Lv66）", "[H1] P5 Akh Morn - Divine Benison [target=mt] (Lv66)")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p5", "p5_9962_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P5 死亡轮回 · 神祝祷（Lv66）", "[H2] P5 Akh Morn - Divine Benison [target=st] (Lv66)")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p5", "p5_9962_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P5 死亡轮回 · 神祝祷（Lv66）", "[H1] P5 Akh Morn - Divine Benison [target=mt] (Lv66)")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p5", "p5_9962_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P5 死亡轮回 · 神祝祷（Lv66）", "[H2] P5 Akh Morn - Divine Benison [target=st] (Lv66)")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p5", "p5_9962_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P5 死亡轮回 · 神祝祷（Lv66）", "[H1] P5 Akh Morn - Divine Benison [target=mt] (Lv66)")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p5", "p5_9962_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P5 死亡轮回 · 神祝祷（Lv66）", "[H2] P5 Akh Morn - Divine Benison [target=st] (Lv66)")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p5", "p5_9962_4", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P5 死亡轮回 · 神祝祷（Lv66）", "[H1] P5 Akh Morn - Divine Benison [target=mt] (Lv66)")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p5", "p5_9962_4", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P5 死亡轮回 · 神祝祷（Lv66）", "[H2] P5 Akh Morn - Divine Benison [target=st] (Lv66)")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();
    }

    private static void TryCastLiturgy(in CombatFrame frame, ITimelineJobContext ctx)
    {
        ctx.InvokeCommand("mit.party.liturgy");
    }
}
