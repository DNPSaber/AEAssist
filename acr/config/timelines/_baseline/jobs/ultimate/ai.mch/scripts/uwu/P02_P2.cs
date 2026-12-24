using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Machinist;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2", "fire-end");

        plan.HoldBurstWindow("p2", 0, 13_525);
        plan.AllowBurstWindow("p2", 13_525, 28_525);

        plan.OnMechanic("p2", "p2_11095_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P2 火神爆裂（击退前开亲疏自行）", "P2 Vulcan Burst (Magical Knockback / Medium) - Arm's Length (knockback immunity)")
            .UseCommand("util.anti_kb")
            .Confirm("arms-length", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2", "p2_11102_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 地狱之火炎 #2（楔子后致命AOE交策动）", "P2 Hellfire (Magical Raidwide / Lethal) - Tactician (party mitigation)")
            .UseCommand("mit.party.tactician")
            .RetryUntilWindowEnd()
            .Confirm("tactician", timeoutMs: 4000, phaseBound: true);
    }
}
