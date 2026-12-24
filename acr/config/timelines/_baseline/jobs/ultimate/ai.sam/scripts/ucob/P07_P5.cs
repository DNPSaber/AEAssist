using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.Samurai;

public sealed class P07_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 10_606, 18_606);
        plan.AllowBurstWindow("p5", 70_606, 85_606);
        plan.AllowBurstWindow("p5", 130_606, 138_606);
        plan.AllowBurstWindow("p5", 190_606, 205_606);
        plan.AllowBurstWindow("p5", 250_606, 258_606);

        plan.OnMechanic("p5_9964_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .Note("P5 无尽顿悟1（黄金巴哈致命AOE交天眼通）", "P5 Morn Afah (Magical Raidwide / Lethal) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .RetryUntilWindowEnd()
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_9964_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5 无尽顿悟2（致命全团AOE交天眼通）", "P5 Morn Afah (Magical Raidwide / Lethal) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .RetryUntilWindowEnd()
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_9962_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5 死亡轮回3（高伤分摊死刑交天眼通）", "P5 Akh Morn (Magical Tankbuster / High) - Tengentsu (personal mitigation) [tank swap]")
            .UseCommand("mit.self.tengentsu")
            .RetryUntilWindowEnd()
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_9964_4", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5 无尽顿悟4（致命全团AOE交天眼通）", "P5 Morn Afah (Magical Raidwide / Lethal) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .RetryUntilWindowEnd()
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
    }
}
