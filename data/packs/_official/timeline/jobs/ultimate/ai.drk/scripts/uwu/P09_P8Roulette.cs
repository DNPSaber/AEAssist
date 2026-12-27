using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.DarkKnight;

public sealed class P09_P8RouletteScript : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p8-wind", "p8-fire", "p8-earth");

        plan.AllowBurstWindow("p8-wind", 0, 1782);
        plan.AllowBurstWindow("p8-fire", 0, 1782);
        plan.AllowBurstWindow("p8-earth", 0, 1782);

        plan.OnMechanic("p8-wind_11093_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 大气爆发 · 雪仇", "[MT] Aerial Blast - Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p8-wind_11093_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 大气爆发 · 暗黑布道 (Lv76+)", "[ST] Aerial Blast - mit.party.dark_missionary (Lv76+)")
            .UseCommand("mit.party.dark_missionary")
            .RetryUntilWindowEnd()
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p8-fire_11102_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 地狱之火炎 · 雪仇", "[ST] Hellfire - Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
    }
}
