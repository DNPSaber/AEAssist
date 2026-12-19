using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Gunbreaker;

public sealed class P06_P5EndScript : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5-end");

        plan.OnMechanic("p5-end", "p5-end_27938_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5退场 真龙爪击（双龙登场物理死刑交铁壁）", "P5 Wyrmclaw (Physical Tankbuster / High) - Rampart (20% personal mitigation) [tank swap, 2 hits]")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5-end", "p5-end_27946_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5退场 真龙爪击（双龙登场物理死刑叠石之心）", "P5 Wyrmclaw (Physical Tankbuster / High) - Heart of Corundum (personal mitigation) [tank swap, 2 hits]")
            .UseCommand("mit.self.heart_of_corundum")
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);
    }
}
