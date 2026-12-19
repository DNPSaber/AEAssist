using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Dragoon;

public sealed class P06_P5EndScript : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5-end");

        plan.OnMechanic("p5-end_27946_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 退场双龙真龙爪击（物理高压死刑交牵制）", "P5 Wyrmclaw (Physical Tankbuster / High) - Feint (party physical mitigation) [tank swap, 2 hits]")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
    }
}
