using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dmad.Astrologian;

public sealed class P04_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

    }
}
