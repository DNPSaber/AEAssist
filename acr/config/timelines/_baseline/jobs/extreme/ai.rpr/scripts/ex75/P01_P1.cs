using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex75.Reaper;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 25000);
        plan.AllowBurstWindow("p1", 65000, 73000);
        plan.AllowBurstWindow("p1", 125000, 145000);

        plan.OnMechanic("p1_49984_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("回归重波动 (全屏魔法致死AOE · 神秘纹护盾回复)", "P1 Great Return to Nothing (Magical Raidwide / Lethal) - Arcane Crest (personal shield)")
            .UseCommand("mit.self.arcane_crest")
            .RetryUntilWindowEnd()
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_50007_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("强爆炸 (死刑魔法高伤 · 神秘纹护盾)", "P1 Violent Burst (Magical Tankbuster / High) - Arcane Crest (personal shield)")
            .UseCommand("mit.self.arcane_crest")
            .RetryUntilWindowEnd()
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_50044_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("深度冻结 (全屏魔法致死AOE · 神秘纹护盾回复)", "P1 Deep Freeze (Magical Raidwide / Lethal) - Arcane Crest (personal shield) [2 hits]")
            .UseCommand("mit.self.arcane_crest")
            .RetryUntilWindowEnd()
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);
    }
}
