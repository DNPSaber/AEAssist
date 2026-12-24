using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Samurai;

public sealed class P04_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4", "p4-end", "p5");

        plan.HoldBurstWindow("p4", 0, 446);
        plan.AllowBurstWindow("p4", 446, 15_446);
        plan.AllowBurstWindow("p4", 25_371, 33_371);

        plan.OnMechanic("p4_25368_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P4 冲击波（救奥尔什方高伤多段AOE交天眼通）", "P4 Shockwave (Magical Multi-Hit / High) - Tengentsu (personal mitigation) [10 hits]")
            .UseCommand("mit.self.tengentsu")
            .RetryUntilWindowEnd()
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_25316_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P4 纯洁心灵（致命全团AOE交天眼通）", "P4 Pure of Heart (Magical Raidwide / Lethal) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .RetryUntilWindowEnd()
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
    }
}
