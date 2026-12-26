using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.DarkKnight;

public sealed class P04_P2EndScript : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2-end");

        plan.OnMechanic("p2-end", "p2-end_9939_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2-END 灵灾之焰（Magical/Raidwide/Lethal）· 雪仇团减", "[ST] P2-END Calamitous Blaze (Magical Raidwide / Lethal) - Reprisal (party mit)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2-end", "p2-end_9939_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2-END 灵灾之焰（魔法AOE）· 暗黑布道（Lv76+，70级同步不可用）", "[ST] P2-END Calamitous Blaze (Magical AoE) - Dark Missionary (Lv76+, unavailable at Lv70 sync)")
            .UseCommand("mit.party.dark_missionary")
            .RetryUntilWindowEnd()
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2-end", "p2-end_9940_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2-END 核爆吐息（魔法）· 弃明投暗", "[MT] P2-END Flare Breath (Magical) - Dark Mind (magic mit)")
            .UseCommand("mit.self.dark_mind")
            .RetryUntilWindowEnd()
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2-end", "p2-end_9940_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2-END 核爆吐息（魔法）· 弃明投暗", "[ST] P2-END Flare Breath (Magical) - Dark Mind (magic mit)")
            .UseCommand("mit.self.dark_mind")
            .RetryUntilWindowEnd()
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);
    }
}
