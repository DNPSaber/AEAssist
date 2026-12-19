using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M9S.Dragoon;

public sealed class P04_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        // 05:05..05:13 / 06:05..06:25 / 07:05..07:13 / 08:05..08:25 爆发窗口
        plan.AllowBurstWindow("p4", 14607, 22607);
        plan.AllowBurstWindow("p4", 74607, 94607);
        plan.AllowBurstWindow("p4", 134607, 142607);
        plan.AllowBurstWindow("p4", 194607, 214607);

        plan.OnMechanic("p4_45963_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("掉落第2轮（物理死刑）→ 牵制减伤", "P4 Plummet (Physical Tankbuster / Medium) - Feint (party physical mitigation) [2 hits]")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_48039_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("终盘物理平A（物理）→ 牵制减伤", "P4 Attack (Physical Tankbuster / Low) - Feint (party physical mitigation) [finale]")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
    }
}
