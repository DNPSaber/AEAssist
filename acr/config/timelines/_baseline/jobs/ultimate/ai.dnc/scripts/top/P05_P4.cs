using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Dancer;

public sealed class P05_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 22555, 30555);

        plan.OnMechanic("p4_31612_1", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .Note("P4 蓝屏（小电视尾段致命AOE交治疗之华尔兹抬血）", "P4 Blue Screen (Magical Raidwide / Lethal) - Curing Waltz (party heal) [finale]")
            .UseCommand("mit.party.curing_waltz")
            .RetryUntilWindowEnd();
    }
}
