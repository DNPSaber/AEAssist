using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.DarkKnight;

public sealed class P06_P5EndScript : ITimelineJobScript
{

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5-end");
    }

}
