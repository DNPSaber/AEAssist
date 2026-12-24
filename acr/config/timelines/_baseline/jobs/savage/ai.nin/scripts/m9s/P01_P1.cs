using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M9S.Ninja;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 20000);


        plan.OnMechanic("p1_45956_1", TimelineAnchor.Impact, leadMs: 7500, windowMs: 2000)
            .Note("魅亡之音 (全场AOE · 魔法/高伤) — 提前残影自保", "P1 Killer Voice (Magical Raidwide / High) - Shade Shift (personal shield)")
            .UseCommand("mit.self.shade_shift")
            .RetryUntilWindowEnd()
            .Confirm("shade-shift", timeoutMs: 4000, phaseBound: true);
    }
}
