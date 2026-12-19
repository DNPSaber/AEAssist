using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M9S.Reaper;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 37091, 45091);
        plan.AllowBurstWindow("p3", 97091, 117091);

        plan.OnMechanic("p3_48039_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (物理死刑平A) → 牵制降伤", "P3 Attack (Physical Tankbuster / Low) - Feint (party physical mitigation) [3 hits]")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_45935_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("致命的闭幕曲 (全屏致命魔法AOE) → 神秘纹护盾与群体回血", "P3 Finale Fatale (Magical Raidwide / Lethal) - Arcane Crest (personal shield)")
            .UseCommand("mit.self.arcane_crest")
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_45951_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("硬核之声 (致命魔法死刑) → 神秘纹自保", "P3 Hardcore (Magical Tankbuster / Lethal) - Arcane Crest (personal shield) [2 hits]")
            .UseCommand("mit.self.arcane_crest")
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_45938_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("贪欲无厌 (全屏魔法高伤) → 神秘纹护盾与群体回血", "P3 Insatiable Thirst (Magical Raidwide / High) - Arcane Crest (personal shield)")
            .UseCommand("mit.self.arcane_crest")
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);
    }
}
