using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M9S.Dragoon;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 25000);
    }
}
