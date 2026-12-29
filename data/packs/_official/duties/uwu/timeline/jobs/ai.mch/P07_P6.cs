using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Machinist;

public sealed class P07_P6Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p6");
    }
}
