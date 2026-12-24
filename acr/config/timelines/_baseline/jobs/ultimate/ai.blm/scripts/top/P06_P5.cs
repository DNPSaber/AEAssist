using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.BlackMage;

public sealed class P06_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 19301, 24605);

        plan.OnMechanic("p5_31624_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 德尔塔代码：＊能＊（群体致命魔法AOE交昏乱）", "P5 Run: ****mi* (Delta Version) (Magical Raidwide / Lethal) - Addle (party magic mitigation)")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd();
    }
}
