using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Summoner;

public sealed class P03_P2EndScript : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2-end");

    }
}
