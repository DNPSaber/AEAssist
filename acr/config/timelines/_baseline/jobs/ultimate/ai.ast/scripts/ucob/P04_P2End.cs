using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.Astrologian;

public sealed class P04_P2EndScript : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2-end");

        plan.OnMechanic("p2-end", "p2-end_9939_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P2-END 灵灾之焰 · 命运之轮10%减伤（Lv58）", "[H1] P2-END Calamitous Blaze - Collective Unconscious (Lv58)")
            .UseCommand("mit.party.collective_unconscious")
            .RetryUntilWindowEnd()
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2-end", "p2-end_9939_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P2-END 灵灾之焰 · 中间学派（Lv80+，70级同步不可用）", "[H2] P2-END Calamitous Blaze - Neutral Sect (Lv80+, unavailable at Lv70 sync)")
            .UseCommand("mit.party.neutral_sect")
            .RetryUntilWindowEnd()
            .Confirm("neutral-sect", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2-end", "p2-end_9939_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P2-END 灵灾之焰 · 大宇宙（Lv90+，70级同步不可用）", "[H1] P2-END Calamitous Blaze - Macrocosmos (Lv90+, unavailable at Lv70 sync)")
            .Run(TryCastMacrocosmos);
    }

    private static void TryCastMacrocosmos(in CombatFrame frame, ITimelineJobContext ctx)
    {
        ctx.InvokeCommand("mit.party.macrocosmos");
    }
}
