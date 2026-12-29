using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Ninja;

public sealed class P07_P6Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p6");

        plan.AllowBurstWindow("p6", 50_029, 57_928);
    }
}
