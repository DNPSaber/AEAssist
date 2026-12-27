using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.Dragoon;

public sealed class P04_P2EndScript : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2-end");
    }
}
