using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Tea.Samurai;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 32_805, 40_805);
        plan.AllowBurstWindow("p2", 92_805, 107_805);

        plan.OnMechanic("p2_18487_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2 光子炮（致命多段伤害交天眼通）", "P2 Photon (Magical Multi-Hit / Lethal) - Tengentsu (personal mitigation) [8 hits]")
            .UseCommand("mit.self.tengentsu")
            .RetryUntilWindowEnd()
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_18496_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2 冲击波2（高伤全团AOE交天眼通）", "P2 Crashing Wave (Magical Raidwide / High) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .RetryUntilWindowEnd()
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_18882_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2 龙卷风2（高伤全团AOE交天眼通）", "P2 Whirlwind (Magical Raidwide / High) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_18487_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2 光子炮2（高伤点名交天眼通）", "P2 Photon (Magical Tankbuster / High) - Tengentsu (personal mitigation) [2 hits]")
            .UseCommand("mit.self.tengentsu")
            .RetryUntilWindowEnd()
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_18503_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 双重火箭飞拳（物理致命死刑交牵制）", "P2 Double Rocket Punch (Physical Tankbuster / Lethal) - Feint (party physical mitigation)")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
    }
}
