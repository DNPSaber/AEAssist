using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.Scholar;

public sealed class P02_P1EndScript : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1-end");

        plan.OnMechanic("p1-end", "p1-end_9912_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P1-END 天崩地裂 · 野战治疗阵10%减伤（Lv50）", "[H1] P1-END Heavensfall - Sacred Soil (Lv50)")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1-end", "p1-end_9912_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P1-END 天崩地裂 · 野战治疗阵10%减伤（Lv50）", "[H2] P1-END Heavensfall - Sacred Soil (Lv50)")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();
    }
}
