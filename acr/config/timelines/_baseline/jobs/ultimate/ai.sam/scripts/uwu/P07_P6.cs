using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Samurai;

public sealed class P07_P6Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p6");

        plan.AllowBurstWindow("p6", 50_029, 57_928);

        plan.OnMechanic("p6_11137_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P6 以太炸弹1（二运高伤全团AOE交天眼通）", "P6 Aetheroplasm (Magical Raidwide / High) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .RetryUntilWindowEnd()
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_11143_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P6 魔导核爆（二运末尾高伤全团AOE交天眼通）", "P6 Tank Purge (Magical Raidwide / High) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .RetryUntilWindowEnd()
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
    }
}
