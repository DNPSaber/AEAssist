using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M9S.Dragoon;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        // 02:05..02:25 2分钟爆发窗口
        plan.AllowBurstWindow("p2", 60866, 80866);

        plan.OnMechanic("p2_48039_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2尾段物理平A（物理）→ 牵制减伤", "P2 Attack (Physical Tankbuster / Low) - Feint (party physical mitigation) [finale]")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
    }
}
