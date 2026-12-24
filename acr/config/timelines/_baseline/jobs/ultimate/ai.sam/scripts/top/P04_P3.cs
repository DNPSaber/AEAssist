using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Samurai;

public sealed class P04_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3", "p3-end");

        plan.AllowBurstWindow("p3", 41_977, 49_977);
        plan.AllowBurstWindow("p3", 104_071, 119_071);

        plan.OnMechanic("p3_31573_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P3 你好，世界（入场致命全团AOE交天眼通）", "P3 Hello, World (Magical Raidwide / Lethal) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .RetryUntilWindowEnd()
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_31574_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P3 严重错误：同步1（高伤全团AOE交天眼通）", "P3 Critical Synchronization Bug (Magical Raidwide / High) - Tengentsu (personal mitigation) [2 hits]")
            .UseCommand("mit.self.tengentsu")
            .RetryUntilWindowEnd()
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_31588_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P3 严重错误（小电视前致命全团AOE交天眼通）", "P3 Critical Error (Magical Raidwide / Lethal) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .RetryUntilWindowEnd()
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
    }
}
