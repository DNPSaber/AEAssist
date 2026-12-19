using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dmad.Paladin;

/// <summary>妖星乱舞绝境战 P1 退场：物理尾刀减伤。</summary>
public sealed class P02_P1EndScript : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1-end");

        plan.OnMechanic("p1-end_49746_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("退场前物理顺劈：圣盾阵减伤", "Attack (Physical Tankbuster / Low) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
    }
}
