using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M12S.Reaper;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 34849, 54849);
        plan.AllowBurstWindow("p3", 94849, 102849);
        plan.AllowBurstWindow("p3", 154849, 174849);
        plan.AllowBurstWindow("p3", 214849, 222849);
        plan.AllowBurstWindow("p3", 274849, 294849);
        plan.AllowBurstWindow("p3", 334849, 342849);
        plan.AllowBurstWindow("p3", 394849, 414849);
        plan.AllowBurstWindow("p3", 454849, 462849);
        plan.AllowBurstWindow("p3", 514849, 534849);
        plan.AllowBurstWindow("p3", 574849, 582849);
        plan.AllowBurstWindow("p3", 634849, 654849);
        plan.AllowBurstWindow("p3", 694849, 700849);

        plan.OnMechanic("p3_46376_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("境中奇焰 (全屏致命魔法AOE) → 神秘纹护盾与群体回血", "P3 Arcadia Aflame (Magical Raidwide / Lethal) - Arcane Crest (personal shield)")
            .UseCommand("mit.self.arcane_crest")
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46367_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (物理高伤死刑) → 牵制降伤", "P3 Attack (Physical Tankbuster / High) - Feint (party physical mitigation) [tank swap, 4 hits]")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46304_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("强力魔法 (连击魔法高伤) → 神秘纹护盾与群体回血", "P3 Mighty Magic (Magical Multi-Hit / High) - Arcane Crest (personal shield) [4 hits]")
            .UseCommand("mit.self.arcane_crest")
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46367_8", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (物理中伤死刑) → 牵制降伤", "P3 Attack (Physical Tankbuster / Medium) - Feint (party physical mitigation) [3 hits]")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46311_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("魔力爆发 (连击魔法高伤) → 神秘纹护盾与群体回血", "P3 Mana Burst (Magical Multi-Hit / High) - Arcane Crest (personal shield) [3 hits]")
            .UseCommand("mit.self.arcane_crest")
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46384_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("阴怒波 (全屏魔法高伤) → 神秘纹护盾与群体回血", "P3 Timeless Spite (Magical Raidwide / High) - Arcane Crest (personal shield) [2 hits]")
            .UseCommand("mit.self.arcane_crest");
        plan.OnMechanic("p3_46334_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("魔力扩散 (全屏魔法高伤) → 神秘纹护盾与群体回血", "P3 Bloody Burst (Magical Raidwide / High) - Arcane Crest (personal shield)")
            .UseCommand("mit.self.arcane_crest")
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46376_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("境中奇焰 (全屏致命魔法AOE) → 神秘纹护盾与群体回血", "P3 Arcadia Aflame (Magical Raidwide / Lethal) - Arcane Crest (personal shield)")
            .UseCommand("mit.self.arcane_crest")
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46369_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("双重飞踢 (致命物理死刑) → 牵制降伤", "P3 Double Sobat (Physical Tankbuster / Lethal) - Feint (party physical mitigation) [tank swap]")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46345_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("境中奇梦 #1 (全屏致命魔法AOE) → 神秘纹护盾与群体回血", "P3 Idyllic Dream (Magical Raidwide / Lethal) - Arcane Crest (personal shield)")
            .UseCommand("mit.self.arcane_crest")
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46322_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("林德布鲁姆陨石 (全屏致命魔法AOE) → 神秘纹护盾与群体回血", "P3 Lindwurm's Meteor (Magical Raidwide / Lethal) - Arcane Crest (personal shield)")
            .UseCommand("mit.self.arcane_crest")
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46367_28", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (物理中伤死刑) → 牵制降伤", "P3 Attack (Physical Tankbuster / Medium) - Feint (party physical mitigation) [6 hits]")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46361_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("重猛击 (全屏魔法高伤) → 神秘纹护盾与群体回血", "P3 Heavy Slam (Magical Raidwide / High) - Arcane Crest (personal shield) [2 hits]")
            .UseCommand("mit.self.arcane_crest")
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46345_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("境中奇梦 #2 (全屏致命魔法AOE) → 神秘纹护盾与群体回血", "P3 Idyllic Dream (Magical Raidwide / Lethal) - Arcane Crest (personal shield)")
            .UseCommand("mit.self.arcane_crest")
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46367_40", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (致命物理死刑) → 牵制降伤", "P3 Attack (Physical Tankbuster / Lethal) - Feint (party physical mitigation) [4 hits]")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
    }
}
