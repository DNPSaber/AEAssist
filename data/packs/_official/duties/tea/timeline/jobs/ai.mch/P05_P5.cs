using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Tea.Machinist;

public sealed class P05_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 25_652, 40_652);
    }
}
