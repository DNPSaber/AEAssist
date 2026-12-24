using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex75.Ninja;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 0, 8125);
        plan.AllowBurstWindow("p3", 53125, 61125);
        plan.AllowBurstWindow("p3", 113125, 128125);
        plan.AllowBurstWindow("p3", 173125, 181125);

        plan.OnMechanic("p3_49972_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("至高无上高伤魔法AOE：开启残影吸收伤害", "P3 Almagest (Magical Raidwide / High) - Shade Shift (personal shield)")
            .UseCommand("mit.self.shade_shift")
            .RetryUntilWindowEnd()
            .Confirm("shade-shift", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_50006_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("连续爆炸高伤魔法分摊：开启残影覆盖连续爆炸", "P3 Burst (Magical Multi-Hit / High) - Shade Shift (personal shield) [3 hits]")
            .UseCommand("mit.self.shade_shift")
            .RetryUntilWindowEnd()
            .Confirm("shade-shift", timeoutMs: 4000, phaseBound: true);
    }
}
