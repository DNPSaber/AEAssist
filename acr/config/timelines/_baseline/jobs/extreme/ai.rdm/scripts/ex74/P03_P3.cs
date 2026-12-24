using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex74.RedMage;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.HoldBurstWindow("p3", 28344, 34163);
        plan.AllowBurstWindow("p3", 34163, 54163);
        plan.AllowBurstWindow("p3", 91778, 99778);
        plan.AllowBurstWindow("p3", 154163, 164075);

        plan.OnMechanic("p3_45699_1", TimelineAnchor.Impact, leadMs: 5000, windowMs: 2000)
            .Note("冲击波 (魔法全屏AOE/高伤 · 昏乱覆盖AOE与后续雷电爆发)", "P3 Shockwave (Magical Raidwide / High) - Addle (party magic mitigation)")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd()
            .Confirm("addle", timeoutMs: 4000, phaseBound: true);
    }
}
