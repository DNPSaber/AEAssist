using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Tea.Samurai;

public sealed class P05_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 25_652, 40_652);

        plan.OnMechanic("p5_18551_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5 正义震荡波（合体高伤多段AOE交天眼通）", "P5 J Wave (Magical Multi-Hit / High) - Tengentsu (personal mitigation) [9 hits]")
            .UseCommand("mit.self.tengentsu")
            .RetryUntilWindowEnd()
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
    }
}
