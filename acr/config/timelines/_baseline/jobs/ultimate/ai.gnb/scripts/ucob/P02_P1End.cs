using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.Gunbreaker;

public sealed class P02_P1EndScript : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1-end");


        plan.OnMechanic("p1-end", "p1-end_9921_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1退场 月华冲（双T死刑交星云）", "P1 Dalamud Dive (Physical Tankbuster / High) - Great Nebula (major personal mitigation)")
            .UseCommand("mit.self.nebula")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1-end", "p1-end_9909_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1退场 巴哈姆特之爪（连续死刑交极光）", "P1 Bahamut's Claw (Physical Tankbuster / High) - Aurora (regen) [tank swap, 5 hits]")
            .UseCommand("mit.self.aurora")
            .RetryUntilWindowEnd();
    }
}
