using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Machinist;

public sealed class P05_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");
    }
}
