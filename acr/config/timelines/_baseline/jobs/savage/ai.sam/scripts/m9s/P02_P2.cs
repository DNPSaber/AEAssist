using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M9S.Samurai;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 60866, 75866);

        plan.OnMechanic("p2_45926_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2 AOE · 施虐的尖啸 (Raidwide/Magical/High) - 天眼通", "P2 Sadistic Screech (Magical Raidwide / High) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .RetryUntilWindowEnd()
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
    }
}
