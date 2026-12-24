using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.RedMage;

public sealed class P07_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 10606, 18606);
        plan.AllowBurstWindow("p5", 70606, 78606);
        plan.AllowBurstWindow("p5", 90776, 110776);
        plan.AllowBurstWindow("p5", 130606, 138606);
        plan.AllowBurstWindow("p5", 190606, 198606);
        plan.AllowBurstWindow("p5", 210776, 230776);
        plan.AllowBurstWindow("p5", 250606, 258606);

        plan.OnMechanic("p5_9964_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 黄金巴哈·首次无尽顿悟（致命AOE交昏乱）", "P5 Morn Afah (Magical Raidwide / Lethal) - Addle (party magic mitigation)")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p5_9964_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 黄金巴哈·四次无尽顿悟（致命AOE交昏乱）", "P5 Morn Afah (Magical Raidwide / Lethal) - Addle (party magic mitigation)")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd();
    }
}
