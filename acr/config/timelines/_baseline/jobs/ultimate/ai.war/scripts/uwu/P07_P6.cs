using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Warrior;

public sealed class P07_P6Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p6");

        plan.AllowBurstWindow("p6", 50029, 57928);

        plan.OnMechanic("p6_11137_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P6 以太炸弹（二运撞球死刑开原初的直觉）", "P6 Aetheroplasm (Magical Tankbuster / High) - Bloodwhetting (personal mitigation & heal)")
            .UseCommand("mit.self.bloodwhetting")
            .RetryUntilWindowEnd()
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p6_11137_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 以太炸弹（二运二轮撞球开铁壁）", "P6 Aetheroplasm (Magical Tankbuster / High) - Rampart (20% personal mitigation) [2 hits]")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p6_11081_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 中高压（二运收尾顺劈开复仇）", "P6 Mesohigh (Magical Tankbuster / Medium) - Damnation (major personal mitigation) [finale]")
            .UseCommand("mit.self.vengeance")
            .RetryUntilWindowEnd()
            .Confirm("vengeance", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p6_11131_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P6 追踪射线（死刑开原初的直觉）", "P6 Homing Lasers (Magical Tankbuster / Low) - Bloodwhetting (personal mitigation & heal)")
            .UseCommand("mit.self.bloodwhetting")
            .RetryUntilWindowEnd()
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
    }
}
