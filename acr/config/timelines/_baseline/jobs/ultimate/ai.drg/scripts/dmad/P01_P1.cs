using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dmad.Dragoon;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 25000);
        plan.AllowBurstWindow("p1", 65000, 73000);
        plan.AllowBurstWindow("p1", 125000, 145000);
        plan.AllowBurstWindow("p1", 185000, 193000);

        plan.OnMechanic("p1_49746_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 开场平A（高伤物理普攻交牵制）", "P1 Attack (Physical Tankbuster / High) - Feint (party physical mitigation) [opener, tank swap, 3 hits]")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_49746_10", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 中段平A（恶狠狠毁荡前后物理普攻交牵制）", "P1 Attack (Physical Tankbuster / High) - Feint (party physical mitigation) [tank swap, 4 hits]")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
    }
}
