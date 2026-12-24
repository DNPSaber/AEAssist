using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.BlackMage;

public sealed class P07_P6Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p6");

        plan.AllowBurstWindow("p6", 160381, 178147);
        plan.HoldBurstWindow("p6", 241126, 245884);

        plan.OnMechanic("p6_33197_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 太阳射线（高伤点名开魔罩自保）", "P6 Solar Ray (Magical Tankbuster / Lethal) - Manaward (personal shield) [tank swap]")
            .UseCommand("mit.self.manaward")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p6_32789_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 欧米茄代码：＊能＊（群体致命魔法AOE交昏乱）", "P6 Run: ****mi* (Omega Version) (Magical Raidwide / Lethal) - Addle (party magic mitigation)")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd();
    }
}
