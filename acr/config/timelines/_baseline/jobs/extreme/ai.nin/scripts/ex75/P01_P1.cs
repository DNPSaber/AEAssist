using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex75.Ninja;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 20000);
        plan.AllowBurstWindow("p1", 65000, 73000);
        plan.AllowBurstWindow("p1", 125000, 140000);

        plan.OnMechanic("p1_49984_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("回归重波动高伤魔法AOE：开启残影自保", "P1 Great Return to Nothing (Magical Raidwide / Lethal) - Shade Shift (personal shield)")
            .UseCommand("mit.self.shade_shift")
            .RetryUntilWindowEnd()
            .Confirm("shade-shift", timeoutMs: 4000, phaseBound: true);
    }
}
