using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M9S.Reaper;

public sealed class P04_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 14607, 22607);
        plan.AllowBurstWindow("p4", 74607, 94607);
        plan.AllowBurstWindow("p4", 134607, 142607);
        plan.AllowBurstWindow("p4", 194607, 214607);

        plan.OnMechanic("p4_45963_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("掉落 (物理死刑) → 牵制降伤", "P4 Plummet (Physical Tankbuster / Medium) - Feint (party physical mitigation) [2 hits]")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_45956_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("魅亡之音 (全屏魔法高伤) → 神秘纹护盾与群体回血", "P4 Killer Voice (Magical Raidwide / High) - Arcane Crest (personal shield)")
            .UseCommand("mit.self.arcane_crest")
            .RetryUntilWindowEnd()
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_45926_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("施虐的尖啸 (全屏魔法高伤) → 神秘纹护盾与群体回血", "P4 Sadistic Screech (Magical Raidwide / High) - Arcane Crest (personal shield)")
            .UseCommand("mit.self.arcane_crest")
            .RetryUntilWindowEnd()
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_45936_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("致命的闭幕曲 (全屏致命魔法AOE) → 神秘纹护盾与群体回血", "P4 Finale Fatale (Magical Raidwide / Lethal) - Arcane Crest (personal shield)")
            .UseCommand("mit.self.arcane_crest")
            .RetryUntilWindowEnd()
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_45983_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("音速集聚 (全屏魔法高伤) → 神秘纹护盾与群体回血", "P4 Ultrasonic Amp (Magical Raidwide / High) - Arcane Crest (personal shield)")
            .UseCommand("mit.self.arcane_crest")
            .RetryUntilWindowEnd()
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_45987_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("爆炸 (魔法高伤死刑) → 神秘纹自保", "P4 Explosion (Magical Tankbuster / High) - Arcane Crest (personal shield)")
            .UseCommand("mit.self.arcane_crest")
            .RetryUntilWindowEnd()
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);
    }
}
