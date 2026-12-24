using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex75.Reaper;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 15395, 23395);
        plan.AllowBurstWindow("p2", 75395, 82270);

        plan.OnMechanic("p2_50013_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("虚无冲击 (连续魔法多段伤害 · 神秘纹护盾回复)", "P2 Empty Shadow (Magical Multi-Hit / Low) - Arcane Crest (personal shield) [4 hits]")
            .UseCommand("mit.self.arcane_crest")
            .RetryUntilWindowEnd()
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_49982_1", TimelineAnchor.Impact, leadMs: 3500, windowMs: 1500)
            .Note("虚无大冲击 (Knockback/Medium) · 亲疏自行防击退", "P2 Looming Emptiness (Magical Knockback / Medium) - Arm's Length (knockback immunity)")
            .UseCommand("util.anti_kb")
            .Confirm("arms-length", timeoutMs: 4000, phaseBound: true);
    }
}
