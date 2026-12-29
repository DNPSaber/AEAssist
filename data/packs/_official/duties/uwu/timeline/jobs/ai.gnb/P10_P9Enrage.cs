using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Gunbreaker;

public sealed class P10_P9EnrageScript : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p9-enrage");

        plan.AllowBurstWindow("p9-enrage", 5_629, 13_629);
        plan.AllowBurstWindow("p9-enrage", 65_629, 73_629);
        plan.AllowBurstWindow("p9-enrage", 86_640, 101_640);
    }
}
