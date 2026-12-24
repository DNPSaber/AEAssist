using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex74.Ninja;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.HoldBurstWindow("p3", 28344, 34163);
        plan.AllowBurstWindow("p3", 34163, 49163);
        plan.AllowBurstWindow("p3", 91778, 99778);
        plan.AllowBurstWindow("p3", 154163, 164075);

        plan.OnMechanic("p3_45680_1", TimelineAnchor.Impact, leadMs: 5500, windowMs: 2000)
            .Note("无控急行高伤物理AOE：离场前开启残影自保", "P3 Unlimited Express (Physical Raidwide / Lethal) - Shade Shift (personal shield)")
            .UseCommand("mit.self.shade_shift")
            .RetryUntilWindowEnd()
            .Confirm("shade-shift", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_45645_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("无尽狂奔高伤物理AOE：对Boss施放牵制减伤", "P3 Runaway Train (Physical Raidwide / Lethal) - Feint (party physical mitigation)")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_45699_1", TimelineAnchor.Impact, leadMs: 5000, windowMs: 2000)
            .Note("冲击波魔法AOE：开启残影吸收伤害", "P3 Shockwave (Magical Raidwide / High) - Shade Shift (personal shield)")
            .UseCommand("mit.self.shade_shift")
            .RetryUntilWindowEnd()
            .Confirm("shade-shift", timeoutMs: 4000, phaseBound: true);
    }
}
