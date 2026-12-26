using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.Sage;

public sealed class P04_P2EndScript : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2-end");

        plan.OnMechanic("p2-end", "p2-end_9939_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P2-END 灵灾之焰 · 坚角清汁10%减伤（Lv50）", "[H1] P2-END Calamitous Blaze - Kerachole (Lv50)")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2-end", "p2-end_9939_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P2-END 灵灾之焰 · 坚角清汁10%减伤（Lv50）", "[H2] P2-END Calamitous Blaze - Kerachole (Lv50)")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2-end", "p2-end_9939_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P2-END 灵灾之焰 · 泛海马（Lv80+，70级同步不可用）", "[H2] P2-END Calamitous Blaze - Panhaima (Lv80+)")
            .UseCommand("mit.party.panhaima")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2-end", "p2-end_9939_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P2-END 灵灾之焰 · 整体论（Lv76+，70级同步不可用）", "[H1] P2-END Calamitous Blaze - Holos (Lv76+)")
            .UseCommand("mit.party.holos")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2-end", "p2-end_9939_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P2-END 灵灾之焰 · 哲学（Lv100，70级同步不可用）", "[H2] P2-END Calamitous Blaze - Philosophia (Lv100)")
            .UseCommand("mit.party.philosophia")
            .RetryUntilWindowEnd();
    }
}
