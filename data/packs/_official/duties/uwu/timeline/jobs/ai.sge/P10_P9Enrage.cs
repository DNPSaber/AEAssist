using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Sage;

public sealed class P10_P9EnrageScript : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p9-enrage");

        plan.AllowBurstWindow("p9-enrage", 86640, 106640);
    }
}
