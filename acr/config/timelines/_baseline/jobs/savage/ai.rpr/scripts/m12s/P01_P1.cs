using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M12S.Reaper;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 25000);
        plan.AllowBurstWindow("p1", 65000, 73000);
        plan.AllowBurstWindow("p1", 125000, 145000);
        plan.AllowBurstWindow("p1", 185000, 193000);

        plan.OnMechanic("p1_46295_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("补天之手 (全屏致命魔法AOE) → 神秘纹护盾与群体回血", "P1 The Fixer (Magical Raidwide / Lethal) - Arcane Crest (personal shield)")
            .UseCommand("mit.self.arcane_crest")
            .RetryUntilWindowEnd()
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_46232_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("致命灾变 (致命魔法死刑) → 神秘纹自保", "P1 Mortal Slayer (Magical Tankbuster / Lethal) - Arcane Crest (personal shield) [2 hits]")
            .UseCommand("mit.self.arcane_crest")
            .RetryUntilWindowEnd()
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_46254_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("细胞轰炸 (全屏致命魔法AOE) → 神秘纹护盾与群体回血", "P1 Fourth-wall Fusion (Magical Raidwide / Lethal) - Arcane Crest (personal shield)")
            .UseCommand("mit.self.arcane_crest")
            .RetryUntilWindowEnd()
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_46260_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("细胞爆炸 (魔法高伤死刑，预留CD覆盖P3开场) → 神秘纹自保", "P1 Dramatic Lysis (Magical Tankbuster / High) - Arcane Crest (personal shield) [opener, 2 hits]")
            .UseCommand("mit.self.arcane_crest")
            .RetryUntilWindowEnd()
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);
    }
}
