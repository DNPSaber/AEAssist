using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Tea.Viper;

public sealed class P07_P6Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p6");

        plan.HoldBurstWindow("p6", 6_670, 77_913);
        plan.AllowBurstWindow("p6", 77913, 81785);
            plan.AllowBurstWindow("p6", 95967, 97913);
        plan.AllowBurstWindow("p6", 134_579, 142_579);
        plan.AllowBurstWindow("p6", 197_913, 217_913);
        plan.AllowBurstWindow("p6", 317_913, 337_913);
        plan.AllowBurstWindow("p6", 374_579, 382_579);
    }
}
