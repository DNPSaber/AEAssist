using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M10S.Ninja;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 20000);
        plan.AllowBurstWindow("p1", 65000, 73000);

        plan.OnMechanic("p1_46518_1", TimelineAnchor.Impact, leadMs: 12500, windowMs: 2000)
            .Note("炽焰冲击 (死刑 · 物理/致命) — 提前牵制", "P1 Hot Impact (Physical Tankbuster / Lethal) - Feint (party physical mitigation)")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_46525_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("浪顶炽火 (死刑 · 魔法/高伤) — 残影自保", "P1 Flame Floater (Magical Tankbuster / High) - Shade Shift (personal shield)")
            .UseCommand("mit.self.shade_shift")
            .RetryUntilWindowEnd()
            .Confirm("shade-shift", timeoutMs: 4000, phaseBound: true);
    }
}
