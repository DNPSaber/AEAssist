using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dmad.Paladin;

/// <summary>妖星乱舞绝境战 P1 退场：物理尾刀减伤。</summary>
public sealed class P02_P1EndScript : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1-end");
    }
}
