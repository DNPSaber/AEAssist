using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M10S.Reaper;

public sealed class P04_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 22397, 42397);
        plan.AllowBurstWindow("p4", 82397, 90397);
        plan.AllowBurstWindow("p4", 142397, 162397);

        plan.OnMechanic("p4_46545_4", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("极限浪波 (全屏连续魔法中伤) → 神秘纹护盾与群体回血", "P4 Xtreme Wave (Magical Raidwide / Medium) - Arcane Crest (personal shield)")
            .UseCommand("mit.self.arcane_crest")
            .RetryUntilWindowEnd()
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_46529_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("空中旋火 (连击魔法中伤) → 神秘纹护盾与群体回血", "P4 Alley-oop Inferno (Magical Multi-Hit / Medium) - Arcane Crest (personal shield) [8 hits]")
            .UseCommand("mit.self.arcane_crest")
            .RetryUntilWindowEnd()
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_46510_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("极限火蛇夺浪 (全屏致命魔法AOE) → 神秘纹护盾与群体回血", "P4 Xtreme Firesnaking (Magical Raidwide / Lethal) - Arcane Crest (personal shield)")
            .UseCommand("mit.self.arcane_crest")
            .RetryUntilWindowEnd()
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_46581_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("炽红返场 (全屏魔法中伤) → 神秘纹护盾与群体回血", "P4 Re-entry Blast (Magical Raidwide / Medium) - Arcane Crest (personal shield)")
            .UseCommand("mit.self.arcane_crest")
            .RetryUntilWindowEnd()
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_46540_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 1500)
            .Note("P4 惊涛骇浪（全团击退）· 亲疏自行防击退", "P4 Sick Swell (Magical Knockback / Medium) - Arm's Length (knockback immunity)")
            .UseCommand("util.anti_kb")
            .Confirm("arms-length", timeoutMs: 4000, phaseBound: true);
    }
}
