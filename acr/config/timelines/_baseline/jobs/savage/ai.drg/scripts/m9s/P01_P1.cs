using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M9S.Dragoon;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        // 00:05..00:25 开场爆发窗口
        plan.AllowBurstWindow("p1", 5000, 25000);

    }
}
