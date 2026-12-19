using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Ninja;

public sealed class P04_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3", "p3-end");

        plan.AllowBurstWindow("p3", 41_977, 49_977);
        plan.AllowBurstWindow("p3", 104_071, 119_071);

        plan.OnMechanic("p3_31744_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 攻击（你好世界后物理死刑交牵制）", "P3 Attack (Physical Tankbuster / High) - Feint (party physical mitigation) [tank swap, 4 hits]")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_31744_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P3 攻击（你好世界中段平砍交残影）", "P3 Attack (Physical Tankbuster / Medium) - Shade Shift (personal shield) [3 hits]")
            .UseCommand("mit.self.shade_shift")
            .Confirm("shade-shift", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_31744_6", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 攻击（尾段物理平砍交牵制）", "P3 Attack (Physical Tankbuster / Medium) - Feint (party physical mitigation) [finale, 3 hits]")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
    }
}
