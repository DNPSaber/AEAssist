using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex75.Reaper;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 0, 13125);
        plan.AllowBurstWindow("p3", 53125, 61125);
        plan.AllowBurstWindow("p3", 113125, 133125);
        plan.AllowBurstWindow("p3", 173125, 181125);

        plan.OnMechanic("p3_49972_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("至高无上 (全屏魔法高伤AOE · 神秘纹护盾回复)", "P3 Almagest (Magical Raidwide / High) - Arcane Crest (personal shield)")
            .UseCommand("mit.self.arcane_crest")
            .RetryUntilWindowEnd()
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_49984_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("回归重波动 (全屏魔法致死AOE · 神秘纹护盾回复)", "P3 Great Return to Nothing (Magical Raidwide / Lethal) - Arcane Crest (personal shield)")
            .UseCommand("mit.self.arcane_crest")
            .RetryUntilWindowEnd()
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_50042_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("核心熔毁 (连续魔法多段高伤 · 神秘纹护盾回复)", "P3 Meltdown (Magical Multi-Hit / High) - Arcane Crest (personal shield) [8 hits]")
            .UseCommand("mit.self.arcane_crest")
            .RetryUntilWindowEnd()
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_49972_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("至高无上 (全屏魔法高伤AOE · 神秘纹护盾回复)", "P3 Almagest (Magical Raidwide / High) - Arcane Crest (personal shield)")
            .UseCommand("mit.self.arcane_crest")
            .RetryUntilWindowEnd()
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);
    }
}
