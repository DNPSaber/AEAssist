using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M9S.DarkKnight;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 60866, 75866);

        plan.OnMechanic("p2_45926_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("施虐的尖啸 (Raidwide/Magical/High) - 弃明投暗", "P2 Sadistic Screech (Magical Raidwide / High) - Dark Mind (personal magic mitigation)")
            .UseCommand("mit.self.dark_mind")
            .RetryUntilWindowEnd()
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);
    }
}
