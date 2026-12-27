using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Dragoon;

public sealed class P09_P8WindScript : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p8-wind");

        plan.AllowBurstWindow("p8-wind", 0, 6782);
    }
}
