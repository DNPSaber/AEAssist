using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Dragoon;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.HoldBurstWindow("p2", 0, 3384);
        plan.AllowBurstWindow("p2", 3384, 23384);
        plan.AllowBurstWindow("p2", 123384, 139313);

        plan.OnMechanic("p2_31742_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 双体欧米茄平A（高伤物理普攻交牵制）", "P2 Attack (Physical Tankbuster / High) - Feint (party physical mitigation) [tank swap, 3 hits]")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
    }
}
