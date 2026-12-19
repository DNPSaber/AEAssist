using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Fru.Dragoon;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 25000);
        plan.AllowBurstWindow("p1", 125000, 145000);

        plan.OnMechanic("p1_40116_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 破坏者高伤平A（死刑连击物理平A交牵制）", "P1 Attack (Physical Tankbuster / Lethal) - Feint (party physical mitigation) [tank swap, 2 hits]")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_40116_6", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 末段高伤平A（光焰圆光后物理平A交牵制）", "P1 Attack (Physical Tankbuster / High) - Feint (party physical mitigation) [tank swap]")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
    }
}
