using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Samurai;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1", "wind-end");

        plan.AllowBurstWindow("p1", 5_000, 20_000);
        plan.HoldBurstWindow("p1", 125_000, 132_344);
        plan.HoldBurstWindow("wind-end", 0, 6_331);

        plan.OnMechanic("p1_11074_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P1 寒风之歌1（开场致命全团AOE交天眼通）", "P1 Mistral Song (Magical Raidwide / Lethal) - Tengentsu (personal mitigation) [opener]")
            .UseCommand("mit.self.tengentsu")
            .RetryUntilWindowEnd()
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_11088_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 下行突风1（物理顺劈死刑交牵制）", "P1 Downburst (Physical Tankbuster / Medium) - Feint (party physical mitigation)")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_11092_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P1 寒风之啸（落地高伤全团AOE交天眼通）", "P1 Mistral Shriek (Magical Raidwide / High) - Tengentsu (personal mitigation) [post-retarget]")
            .UseCommand("mit.self.tengentsu")
            .RetryUntilWindowEnd()
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_11189_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P1 超级气旋2（高伤多段AOE交天眼通）", "P1 Super Cyclone (Magical Multi-Hit / High) - Tengentsu (personal mitigation) [3 hits]")
            .UseCommand("mit.self.tengentsu")
            .RetryUntilWindowEnd()
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_11093_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P1 大气爆发（大招落地致命全团AOE交天眼通）", "P1 Aerial Blast (Magical Raidwide / Lethal) - Tengentsu (personal mitigation) [post-retarget]")
            .UseCommand("mit.self.tengentsu")
            .RetryUntilWindowEnd()
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_11083_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P1 寒风之歌2（高伤全团AOE交天眼通）", "P1 Mistral Song (Magical Raidwide / High) - Tengentsu (personal mitigation) [2 hits]")
            .UseCommand("mit.self.tengentsu")
            .RetryUntilWindowEnd()
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_11088_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 下行突风2（物理顺劈死刑交牵制）", "P1 Downburst (Physical Tankbuster / High) - Feint (party physical mitigation)")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
    }
}
