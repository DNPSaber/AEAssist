using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.WhiteMage;

public sealed class P04_P2EndScript : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2-end");

        plan.OnMechanic("p2-end", "p2-end_9939_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P2-END 灵灾之焰 · 全大赦（Lv70）", "[H1] P2-END Calamitous Blaze - Plenary Indulgence (Lv70)")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2-end", "p2-end_9939_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P2-END 灵灾之焰 · 节制10%团减（Lv80+，70级同步不可用）", "[H2] P2-END Calamitous Blaze - Temperance (Lv80+, unavailable at Lv70 sync)")
            .UseCommand("mit.party.temperance")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2-end", "p2-end_9939_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P2-END 灵灾之焰 · 礼仪之铃（Lv90+，70级同步不可用）", "[H1] P2-END Calamitous Blaze - Liturgy of the Bell (Lv90+, unavailable at Lv70 sync)")
            .Run(TryCastLiturgy);
    }

    private static void TryCastLiturgy(in CombatFrame frame, ITimelineJobContext ctx)
    {
        ctx.InvokeCommand("mit.party.liturgy");
    }
}
