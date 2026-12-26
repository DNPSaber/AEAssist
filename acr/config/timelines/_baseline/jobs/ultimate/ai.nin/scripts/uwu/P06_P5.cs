using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Ninja;

public sealed class P06_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 82_235, 97_235);
    }
}
