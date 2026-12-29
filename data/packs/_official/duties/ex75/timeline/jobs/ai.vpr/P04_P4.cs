using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex75.Viper;

public sealed class P04_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 50_030, 70_030);
    }
}
