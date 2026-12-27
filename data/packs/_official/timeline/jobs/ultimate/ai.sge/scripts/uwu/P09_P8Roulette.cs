using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Sage;

public sealed class P09_P8RouletteScript : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p8-wind", "p8-fire", "p8-earth");

        plan.AllowBurstWindow("p8-wind", 0, 6782);
        plan.AllowBurstWindow("p8-fire", 0, 6782);
        plan.AllowBurstWindow("p8-earth", 0, 6782);

        plan.OnMechanic("p8-wind", "p8-wind_11093_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 大气爆发 · 坚角清汁 (Lv78+)", "[H2] Aerial Blast - Kerachole (Lv78+)")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p8-fire", "p8-fire_11102_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 地狱之火炎 · 坚角清汁 (Lv78+)", "[H1] Hellfire - Kerachole (Lv78+)")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
    }
}
