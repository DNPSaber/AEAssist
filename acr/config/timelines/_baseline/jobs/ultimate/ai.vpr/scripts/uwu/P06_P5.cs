using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Viper;

public sealed class P06_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 82_235, 99_023);
    }
}
