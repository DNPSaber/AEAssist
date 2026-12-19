using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Ninja;

public sealed class P07_P6Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p6");

        plan.AllowBurstWindow("p6", 40_381, 55_381);
        plan.AllowBurstWindow("p6", 160_381, 175_381);
        plan.AllowBurstWindow("p6", 218_287, 226_287);
        plan.HoldBurstWindow("p6", 241_126, 245_884);

        plan.OnMechanic("p6_31490_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P6 太阳射线（欧米茄前死刑与全屏AOE交残影）", "P6 Solar Ray (Magical Tankbuster / Lethal) - Shade Shift (personal shield) [tank swap]")
            .UseCommand("mit.self.shade_shift")
            .Confirm("shade-shift", timeoutMs: 4000, phaseBound: true);
    }
}
