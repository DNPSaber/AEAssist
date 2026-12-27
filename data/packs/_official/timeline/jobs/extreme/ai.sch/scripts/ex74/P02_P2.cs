using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex74.Scholar;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");
    }
}
