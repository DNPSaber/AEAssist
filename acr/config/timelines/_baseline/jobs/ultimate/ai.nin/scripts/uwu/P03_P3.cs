using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Ninja;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.HoldBurstWindow("p3", 31_699, 44_024);
        plan.AllowBurstWindow("p3", 44_024, 59_024);
        plan.AllowBurstWindow("p3", 70_830, 78_830);
        plan.AllowBurstWindow("p3", 130_830, 138_492);

        plan.OnMechanic("p3_11107_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 山崩（一运前物理死刑交牵制）", "P3 Mountain Buster (Physical Tankbuster / Lethal) - Feint (party physical mitigation)")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_11107_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 山崩（尾段物理死刑交牵制）", "P3 Mountain Buster (Physical Tankbuster / Lethal) - Feint (party physical mitigation) [finale]")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
    }
}
