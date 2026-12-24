using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Samurai;

public sealed class P06_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 19301, 24605);

        plan.OnMechanic("p5_31624_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5 代码：＊能＊（德尔塔致命全团AOE交天眼通）", "P5 Run: ****mi* (Delta Version) (Magical Raidwide / Lethal) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .RetryUntilWindowEnd()
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_31529_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5 能量投射（德尔塔上天高伤全团AOE开天眼通自保）", "P5 Pile Pitch (Magical Raidwide / High) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p5_33196_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5 太阳射线2（落地致命魔法死刑交天眼通）", "P5 Solar Ray (Magical Tankbuster / Lethal) - Tengentsu (personal mitigation) [post-retarget, tank swap]")
            .UseCommand("mit.self.tengentsu")
            .RetryUntilWindowEnd()
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
    }
}
