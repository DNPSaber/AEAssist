using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M9S.Viper;

public sealed class P04_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 14607, 22607);
        plan.AllowBurstWindow("p4", 74607, 94607);
        plan.AllowBurstWindow("p4", 134607, 142607);
        plan.AllowBurstWindow("p4", 194607, 214607);

        plan.OnMechanic("p4_45963_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("掉落 (TankBuster/Medium) - P4开场双连物理死刑，牵制减伤", "P4 Plummet (Physical Tankbuster / Medium) - Feint (party physical mitigation) [opener, 2 hits]")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_48039_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (TankBuster/Low) - 狂暴前物理死刑，牵制收尾", "P4 Attack (Physical Tankbuster / Low) - Feint (party physical mitigation) [finale]")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
    }
}
