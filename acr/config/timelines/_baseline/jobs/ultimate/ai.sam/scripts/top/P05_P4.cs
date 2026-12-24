using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Samurai;

public sealed class P05_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 22_555, 30_555);

        plan.OnMechanic("p4_31615_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P4 波动炮1（高伤全团AOE交天眼通）", "P4 Wave Cannon (Magical Raidwide / High) - Tengentsu (personal mitigation) [2 hits]")
            .UseCommand("mit.self.tengentsu")
            .RetryUntilWindowEnd()
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_31612_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P4 蓝屏（转P5上天致命AOE开天眼通自保）", "P4 Blue Screen (Magical Raidwide / Lethal) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .RetryUntilWindowEnd();
    }
}
