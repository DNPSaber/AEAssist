using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Ninja;

public sealed class P08_P7Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p7");

        plan.HoldBurstWindow("p7", 0, 58_324);
        plan.AllowBurstWindow("p7", 58_324, 73_324);
        plan.AllowBurstWindow("p7", 92_403, 100_403);
        plan.AllowBurstWindow("p7", 152_403, 160_403);
        plan.AllowBurstWindow("p7", 178_324, 193_324);
        plan.AllowBurstWindow("p7", 212_403, 220_403);
        plan.AllowBurstWindow("p7", 272_403, 280_403);
        plan.AllowBurstWindow("p7", 298_324, 313_324);

        plan.OnMechanic("p7_31649_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P6 宇宙记忆（阿尔法欧米茄开场致命AOE交残影）", "P6 Cosmo Memory (Magical Raidwide / Lethal) - Shade Shift (personal shield) [opener]")
            .UseCommand("mit.self.shade_shift")
            .RetryUntilWindowEnd()
            .Confirm("shade-shift", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_31656_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P6 宇宙龙炎（二轮致命全屏分摊AOE交残影）", "P6 Cosmo Dive (Magical Raidwide / Lethal) - Shade Shift (personal shield)")
            .UseCommand("mit.self.shade_shift")
            .RetryUntilWindowEnd()
            .Confirm("shade-shift", timeoutMs: 4000, phaseBound: true);
    }
}
