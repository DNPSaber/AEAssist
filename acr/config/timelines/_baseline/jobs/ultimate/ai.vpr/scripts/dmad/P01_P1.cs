using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dmad.Viper;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5_000, 25_000);
        plan.AllowBurstWindow("p1", 65_000, 73_000);
        plan.AllowBurstWindow("p1", 125_000, 145_000);
        plan.AllowBurstWindow("p1", 185_000, 193_000);
    }
}
