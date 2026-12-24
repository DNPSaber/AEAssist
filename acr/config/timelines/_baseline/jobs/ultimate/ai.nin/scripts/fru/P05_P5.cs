using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Fru.Ninja;

public sealed class P05_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 0, 8_217);
        plan.AllowBurstWindow("p5", 113_217, 128_217);
        plan.AllowBurstWindow("p5", 143_552, 151_552);
        plan.AllowBurstWindow("p5", 203_552, 211_552);
        plan.AllowBurstWindow("p5", 233_217, 248_217);
        plan.AllowBurstWindow("p5", 263_552, 271_552);
        plan.AllowBurstWindow("p5", 323_552, 331_552);
        plan.AllowBurstWindow("p5", 353_217, 363_552);

        plan.OnMechanic("p5_40315_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 光与暗的孤翼（一轮致命物理死刑交牵制）", "P5 Wings Dark and Light (Physical Tankbuster / Lethal) - Feint (party physical mitigation) [tank swap]")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_40306_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P5 光尘之剑（二轮致命全屏AOE交残影）", "P5 Fulgent Blade (Physical Raidwide / Lethal) - Shade Shift (personal shield)")
            .UseCommand("mit.self.shade_shift")
            .RetryUntilWindowEnd()
            .Confirm("shade-shift", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_40315_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 光与暗的孤翼（二轮致命物理死刑交牵制）", "P5 Wings Dark and Light (Physical Tankbuster / Lethal) - Feint (party physical mitigation) [tank swap]")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
    }
}
