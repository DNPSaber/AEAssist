using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Monk;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2", "fire-end");

        plan.HoldBurstWindow("p2", 0, 13525);
        plan.AllowBurstWindow("p2", 13525, 33525);
        plan.AllowBurstWindow("p2", 52656, 60656);

        plan.OnMechanic("p2_11095_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P2 火神爆裂（击退前开亲疏自行）", "P2 Vulcan Burst (Magical Knockback / Medium) - Arm's Length (knockback immunity)")
            .UseCommand("util.anti_kb")
            .Confirm("arms-length", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_11096_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P2 火狱之炎（中段连续分摊开金刚极意自保）", "P2 Infernal Surge (Magical Multi-Hit / Medium) - Riddle of Earth (personal mitigation) [6 hits]")
            .UseCommand("mit.self.riddle_of_earth")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_11102_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2 地狱之火炎 #2（楔子后致命AOE交真言增疗）", "P2 Hellfire (Magical Raidwide / Lethal) - Mantra (party healing boost)")
            .UseCommand("mit.party.mantra")
            .RetryUntilWindowEnd()
            .Confirm("mantra", timeoutMs: 4000, phaseBound: true);
    }
}
