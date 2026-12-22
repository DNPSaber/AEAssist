using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Viper;

public sealed class P07_P6Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p6");

        plan.AllowBurstWindow("p6", 160_381, 178_147);
        plan.HoldBurstWindow("p6", 241_126, 245_884);
    }
}
