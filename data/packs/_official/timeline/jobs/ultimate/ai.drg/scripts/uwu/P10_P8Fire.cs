using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Dragoon;

public sealed class P10_P8FireScript : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p8-fire");

        plan.AllowBurstWindow("p8-fire", 0, 6782);
    }
}
