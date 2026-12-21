using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Viper;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.HoldBurstWindow("p2", 0, 3_384);
        plan.AllowBurstWindow("p2", 3_384, 23_384);
        plan.AllowBurstWindow("p2", 123_384, 139_313);
    }
}
