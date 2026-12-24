using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Summoner;

public sealed class P06_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 19301, 24605);

        plan.OnMechanic("p5_31624_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 代码：＊能＊（德尔塔开场致命AOE交昏乱）", "P5 Run: ****mi* (Delta Version) (Magical Raidwide / Lethal) - Addle (party magic mitigation) [opener]")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p5_31529_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P5 能量投射（德尔塔高伤全屏AOE交守护之光）", "P5 Pile Pitch (Magical Raidwide / High) - Radiant Aegis (personal shield)")
            .UseCommand("mit.self.radiant_aegis")
            .RetryUntilWindowEnd();
    }
}
