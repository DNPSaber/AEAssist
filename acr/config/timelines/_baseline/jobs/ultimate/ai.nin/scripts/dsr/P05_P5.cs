using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Ninja;

public sealed class P05_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 82_362, 92_170);

        plan.OnMechanic("p5_27530_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P5 螺旋枪（风枪致命死刑与古代爆震连段交残影）", "P5 Spiral Pierce (Magical Tankbuster / Lethal) - Shade Shift (personal shield) [2 hits]")
            .UseCommand("mit.self.shade_shift")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p5_25543_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 天踵（风枪后致命物理死刑交牵制）", "P5 Heavenly Heel (Physical Tankbuster / Lethal) - Feint (party physical mitigation) [tank swap]")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
    }
}
