using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex75.Astrologian;

public sealed class P04_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 49530, 69530);

        plan.OnMechanic("p4", "p4_49985_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 聚能波动1 (魔法死刑/中伤) · 耀星威光单减(MT)", "[H1] P4 Passage of Naught 1 (Magical TB/Med) - Exaltation (MT)")
            .UseCommand("mit.ally.exaltation", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd()
            .Confirm("exaltation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4", "p4_49985_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 聚能波动1 (魔法死刑/中伤) · 耀星威光单减(ST)", "[H2] P4 Passage of Naught 1 (Magical TB/Med) - Exaltation (ST)")
            .UseCommand("mit.ally.exaltation", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd()
            .Confirm("exaltation", timeoutMs: 4000, phaseBound: true);
    }
}
