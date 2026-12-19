using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dmad.Dragoon;

public sealed class P05_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 73898, 93898);
        plan.AllowBurstWindow("p4", 133898, 141898);
        plan.AllowBurstWindow("p4", 193898, 213898);
        plan.AllowBurstWindow("p4", 253898, 261898);

        plan.OnMechanic("p4_49744_20", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 末段卡奥斯平A（高伤物理普攻交牵制）", "P4 Attack (Physical Tankbuster / High) - Feint (party physical mitigation) [tank swap]")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
    }
}
