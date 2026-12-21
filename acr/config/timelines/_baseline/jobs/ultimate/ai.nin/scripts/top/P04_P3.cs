using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Ninja;

public sealed class P04_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3", "p3-end");

        plan.AllowBurstWindow("p3", 41_977, 49_977);
        plan.AllowBurstWindow("p3", 104_071, 119_071);
    }
}
