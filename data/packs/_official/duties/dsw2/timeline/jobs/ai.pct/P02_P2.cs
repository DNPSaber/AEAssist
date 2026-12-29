using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Pictomancer;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 46317, 54317);
        plan.AllowBurstWindow("p2", 73845, 93845);
        plan.AllowBurstWindow("p2", 106317, 114317);
    }
}
