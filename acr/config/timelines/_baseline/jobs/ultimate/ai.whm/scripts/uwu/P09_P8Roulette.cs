using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.WhiteMage;

public sealed class P09_P8RouletteScript : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p8-wind", "p8-fire", "p8-earth");

        plan.AllowBurstWindow("p8-wind", 0, 1782);
        plan.AllowBurstWindow("p8-fire", 0, 1782);
        plan.AllowBurstWindow("p8-earth", 0, 1782);

        plan.OnMechanic("p8-wind_11093_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 大气爆发 · 全大赦", "[H1] Aerial Blast - Plenary Indulgence")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p8-fire_11102_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 地狱之火炎 · 全大赦", "[H2] Hellfire - Plenary Indulgence")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd();
    }
}
