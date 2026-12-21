using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M9S.Dragoon;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        // 02:05..02:25 2分钟爆发窗口
        plan.AllowBurstWindow("p2", 60866, 80866);

    }
}
