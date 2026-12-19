using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Warrior;

public sealed class P06_P5EndScript : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5-end");

        plan.OnMechanic("p5-end_27946_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5 退场真龙爪击（双龙落地高伤死刑开原初的血气）", "P5 Wyrmclaw (Physical Tankbuster / High) - Bloodwhetting (personal mitigation & heal) [post-retarget, tank swap, 2 hits]")
            .UseCommand("mit.self.bloodwhetting");
    }
}
