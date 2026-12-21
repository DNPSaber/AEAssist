using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex74.WhiteMage;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

    }
}
