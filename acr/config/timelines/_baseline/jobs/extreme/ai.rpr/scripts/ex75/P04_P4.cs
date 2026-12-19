using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex75.Reaper;

public sealed class P04_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 50030, 70030);

        plan.OnMechanic("p4_49985_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("聚能波动 (死刑魔法中伤 · 神秘纹护盾)", "P4 Passage of Naught (Magical Tankbuster / Medium) - Arcane Crest (personal shield)")
            .UseCommand("mit.self.arcane_crest")
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_49937_5", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("攻击 (死刑魔法中伤 · 神秘纹护盾)", "P4 Attack (Magical Tankbuster / Medium) - Arcane Crest (personal shield)")
            .UseCommand("mit.self.arcane_crest")
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);
    }
}
