using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex74.Monk;

public sealed class P04_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 0, 10088);
        plan.AllowBurstWindow("p4", 47703, 55703);

        plan.OnMechanic("p4_45707_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("脱轨捶打 (全屏物理高伤AOE) · 牵制", "P4 Derailment Siege (Physical Raidwide / High) - Feint (party physical mitigation)")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
    }
}
