using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex74.Reaper;

public sealed class P04_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 0, 10088);
        plan.AllowBurstWindow("p4", 47703, 55703);

        plan.OnMechanic("p4_45714_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("重雷 (连续魔法多段伤害 · 神秘纹护盾回复)", "P4 Hyperconductive Plasma (Magical Multi-Hit / Low) - Arcane Crest (personal shield)")
            .UseCommand("mit.self.arcane_crest")
            .RetryUntilWindowEnd()
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);
    }
}
