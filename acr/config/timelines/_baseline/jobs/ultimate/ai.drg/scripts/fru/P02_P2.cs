using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Fru.Dragoon;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 17047, 25047);
        plan.AllowBurstWindow("p2", 77047, 97047);
        plan.HoldBurstWindow("p2", 179036, 204787);
        plan.AllowBurstWindow("p2", 204787, 224787);
        plan.AllowBurstWindow("p2", 257047, 265047);

        plan.OnMechanic("p2_40176_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 镜中奇观后平A（物理平A减伤交牵制）", "P2 Attack (Physical Tankbuster / Medium) - Feint (party physical mitigation) [2 hits]")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
    }
}
