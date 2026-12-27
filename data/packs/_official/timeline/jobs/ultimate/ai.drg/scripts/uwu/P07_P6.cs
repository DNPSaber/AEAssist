using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Dragoon;

public sealed class P07_P6Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p6");

        plan.AllowBurstWindow("p6", 0, 3212);
        plan.AllowBurstWindow("p6", 50029, 57928);
    }
}
