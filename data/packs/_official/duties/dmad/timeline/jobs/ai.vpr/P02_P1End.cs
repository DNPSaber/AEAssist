using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dmad.Viper;

public sealed class P02_P1EndScript : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1-end");
    }
}
