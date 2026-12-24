using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Dancer;

public sealed class P07_P6Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p6");

        plan.AllowBurstWindow("p6", 0, 3212);
        plan.AllowBurstWindow("p6", 50029, 57928);

        plan.OnMechanic("p6_11143_1", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .Note("P6 二运魔导核爆（高伤AOE后交治疗之华尔兹抬血）", "P6 Tank Purge (Magical Raidwide / High) - Curing Waltz (party heal)")
            .UseCommand("mit.party.curing_waltz")
            .RetryUntilWindowEnd();
    }
}
