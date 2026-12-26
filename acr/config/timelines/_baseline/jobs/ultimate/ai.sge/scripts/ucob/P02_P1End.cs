using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.Sage;

public sealed class P02_P1EndScript : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1-end");

        plan.OnMechanic("p1-end", "p1-end_9912_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P1-END 天崩地裂 · 坚角清汁10%减伤（Lv50）", "[H1] P1-END Heavensfall - Kerachole (Lv50)")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1-end", "p1-end_9912_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P1-END 天崩地裂 · 坚角清汁10%减伤（Lv50）", "[H2] P1-END Heavensfall - Kerachole (Lv50)")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
    }
}
