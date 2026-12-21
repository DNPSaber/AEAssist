using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dmad.Viper;

public sealed class P05_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 73_898, 93_898);
        plan.AllowBurstWindow("p4", 133_898, 141_898);
        plan.AllowBurstWindow("p4", 193_898, 213_898);
        plan.AllowBurstWindow("p4", 253_898, 261_898);
    }
}
