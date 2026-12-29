using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Pictomancer;

public sealed class P10_P9EnrageScript : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p9-enrage");

        plan.AllowBurstWindow("p9-enrage", 5629, 13629);
        plan.AllowBurstWindow("p9-enrage", 65629, 73629);
        plan.AllowBurstWindow("p9-enrage", 86640, 106640);
    }
}
