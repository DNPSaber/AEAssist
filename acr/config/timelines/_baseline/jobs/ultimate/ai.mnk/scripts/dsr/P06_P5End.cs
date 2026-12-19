using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Monk;

public sealed class P06_P5EndScript : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5-end");

        plan.OnMechanic("p5-end_27946_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5-end 真龙爪击（双龙落地高伤物理死刑交牵制）", "P5-end Wyrmclaw (Physical Tankbuster / High) - Feint (party physical mitigation) [post-retarget, tank swap, 2 hits]")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
    }
}
