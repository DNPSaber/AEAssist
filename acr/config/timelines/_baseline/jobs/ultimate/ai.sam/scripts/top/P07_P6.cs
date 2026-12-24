using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Samurai;

public sealed class P07_P6Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p6");

        plan.AllowBurstWindow("p6", 160_381, 175_381);
        plan.HoldBurstWindow("p6", 241_126, 245_884);

        plan.OnMechanic("p6_32788_1", TimelineAnchor.Impact, leadMs: 0, windowMs: 2000)
            .Note("P6 代码：＊能＊（西格玛致命全团AOE交天眼通）", "P6 Run: ****mi* (Sigma Version) (Magical Raidwide / Lethal) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .RetryUntilWindowEnd()
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_31602_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P6 超能脉冲（西格玛上天高伤分摊开天眼通自保）", "P6 Hyper Pulse (Magical Tankbuster / High) - Tengentsu (personal mitigation) [2 hits]")
            .UseCommand("mit.self.tengentsu")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p6_31625_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P6 你好，近处世界（西格玛点名开天眼通自保）", "P6 Hello, Near World (Magical Tankbuster / High) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p6_32789_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P6 代码：＊能＊（欧米茄致命全团AOE交天眼通）", "P6 Run: ****mi* (Omega Version) (Magical Raidwide / Lethal) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .RetryUntilWindowEnd()
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_33040_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P6 你好，远处世界（欧米茄上天点名开天眼通自保）", "P6 Hello, Distant World (Magical Tankbuster / High) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p6_33197_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P6 太阳射线2（欧米茄落地致命死刑交天眼通）", "P6 Solar Ray (Magical Tankbuster / Lethal) - Tengentsu (personal mitigation) [post-retarget, tank swap]")
            .UseCommand("mit.self.tengentsu")
            .RetryUntilWindowEnd()
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_32626_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P6 盲信（转P6末段高伤AOE开天眼通自保）", "P6 Blind Faith (Magical Raidwide / High) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .RetryUntilWindowEnd();
    }
}
