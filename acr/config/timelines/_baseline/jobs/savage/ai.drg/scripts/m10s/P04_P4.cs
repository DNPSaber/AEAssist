using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M10S.Dragoon;

public sealed class P04_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        // 06:05..06:25 / 07:05..07:13 / 08:05..08:25 爆发窗口
        plan.AllowBurstWindow("p4", 22397, 42397);
        plan.AllowBurstWindow("p4", 82397, 90397);
        plan.AllowBurstWindow("p4", 142397, 162397);

        plan.OnMechanic("p4_48639_7", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("终盘物理死刑平A（物理）→ 牵制减伤", "P4 Attack (Physical Tankbuster / Medium) - Feint (party physical mitigation) [finale]")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
    }
}
