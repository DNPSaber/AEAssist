using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Dragoon;

public sealed class P06_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 19301, 24605);
    }
}
