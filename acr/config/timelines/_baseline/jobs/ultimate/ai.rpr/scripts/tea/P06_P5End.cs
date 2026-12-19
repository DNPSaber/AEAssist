using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Tea.Reaper;

public sealed class P06_P5EndScript : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5-end");

        plan.HoldBurstWindow("p5-end", 6_670, 77_913);
        plan.AllowBurstWindow("p5-end", 77_913, 81_430);

        plan.OnMechanic("p5-end", "p5-end_19083_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 退场攻击（完美亚历山大起手物理死刑交牵制）", "P5 Attack (Physical Tankbuster / High) - Feint (party physical mitigation) [opener, tank swap, 2 hits]")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
    }
}
