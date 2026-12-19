using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.Warrior;

public sealed class P02_P1EndScript : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1-end");

        plan.AllowBurstWindow("p1-end", 0, 4355);

        plan.OnMechanic("p1-end_9921_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 退场月华冲（奈尔落地高伤死刑开复仇）", "P1 Dalamud Dive (Physical Tankbuster / High) - Damnation (major personal mitigation) [post-retarget]")
            .UseCommand("mit.self.vengeance");
    }
}
