using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.Sage;

public sealed class P02_P1EndScript : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1-end");


        plan.OnMechanic("p1-end_9912_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1转场 天崩地裂（高伤AOE交泛输血覆盖后续陨石流）", "P1 Heavensfall (Magical Raidwide / High) - Panhaima (party multi-stack shield) [intermission]")
            .UseCommand("mit.party.panhaima")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1-end_9920_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1转场 陨石流（连续点名高伤交整体论）", "P1 Meteor Stream (Physical Multi-Hit / High) - Holos (party heal, shield & 10% mitigation) [intermission, 4 hits]")
            .UseCommand("mit.party.holos")
            .RetryUntilWindowEnd();
    }
}
