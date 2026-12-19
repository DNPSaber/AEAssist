using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Samurai;

public sealed class P06_P5EndScript : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5-end");

        plan.OnMechanic("p5-end_27946_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5-End 真龙爪击（双龙入场高伤物理死刑交天眼通）", "P5-End Wyrmclaw (Physical Tankbuster / High) - Tengentsu (personal mitigation) [tank swap, 2 hits]")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5-end_27938_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5-End 真龙爪击（双龙物理死刑交牵制）", "P5-End Wyrmclaw (Physical Tankbuster / High) - Feint (party physical mitigation) [tank swap, 2 hits]")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
    }
}
