using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Paladin;

public sealed class P06_P5EndScript : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5-end");

        plan.OnMechanic("p5-end_27946_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5-End 真龙爪击（双龙降临物理死刑交圣盾阵）", "P5-End Wyrmclaw (Physical Tankbuster / High) - Holy Sheltron (personal mitigation) [tank swap, 2 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p5-end_27938_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5-End 真龙爪击（双龙降临物理死刑开铁壁）", "P5-End Wyrmclaw (Physical Tankbuster / High) - Rampart (20% personal mitigation) [tank swap, 2 hits]")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
    }
}
