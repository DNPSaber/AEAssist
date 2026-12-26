using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.DarkKnight;

public sealed class P02_P1EndScript : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1-end");

        plan.OnMechanic("p1-end", "p1-end_9912_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P1-END 天崩地裂（魔法AOE）· 暗黑布道（Lv76+，70级同步不可用）", "[ST] P1-END Heavensfall (Magical AoE) - Dark Missionary (Lv76+, unavailable at Lv70 sync)")
            .UseCommand("mit.party.dark_missionary")
            .RetryUntilWindowEnd()
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);
    }
}
