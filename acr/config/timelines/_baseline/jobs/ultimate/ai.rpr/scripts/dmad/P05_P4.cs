using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dmad.Reaper;

public sealed class P05_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 73_898, 93_898);
        plan.AllowBurstWindow("p4", 133_898, 141_898);
        plan.AllowBurstWindow("p4", 193_898, 213_898);
        plan.AllowBurstWindow("p4", 253_898, 261_898);

        plan.OnMechanic("p4", "p4_47858_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P4 高伤全屏AOE #1（开神秘纹自保）", "P4 _rsv_47858_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Raidwide / High) - Arcane Crest (personal shield)")
            .UseCommand("mit.self.arcane_crest")
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4", "p4_49746_5", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 攻击 #5（物理死刑交牵制）", "P4 Attack (Physical Tankbuster / Medium) - Feint (party physical mitigation)")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4", "p4_47861_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P4 致命死刑分摊（开神秘纹自保）", "P4 _rsv_47861_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Tankbuster / Lethal) - Arcane Crest (personal shield) [2 hits]")
            .UseCommand("mit.self.arcane_crest")
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4", "p4_47844_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P4 高伤多段分摊（开神秘纹自保）", "P4 _rsv_47844_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Multi-Hit / High) - Arcane Crest (personal shield) [9 hits]")
            .UseCommand("mit.self.arcane_crest")
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4", "p4_47850_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P4 致命全屏AOE（开神秘纹自保）", "P4 _rsv_47850_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Raidwide / Lethal) - Arcane Crest (personal shield)")
            .UseCommand("mit.self.arcane_crest")
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4", "p4_49746_16", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 攻击 #16（物理死刑交牵制）", "P4 Attack (Physical Tankbuster / Medium) - Feint (party physical mitigation)")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4", "p4_47868_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P4 致命多段连击 #1（开神秘纹自保）", "P4 _rsv_47868_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Multi-Hit / Lethal) - Arcane Crest (personal shield) [3 hits]")
            .UseCommand("mit.self.arcane_crest")
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4", "p4_47868_4", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P4 致命多段连击 #2（开神秘纹自保）", "P4 _rsv_47868_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Multi-Hit / Lethal) - Arcane Crest (personal shield) [3 hits]")
            .UseCommand("mit.self.arcane_crest")
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4", "p4_47875_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P4 尾段致命全屏AOE（开神秘纹自保）", "P4 _rsv_47875_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Raidwide / Lethal) - Arcane Crest (personal shield) [finale]")
            .UseCommand("mit.self.arcane_crest")
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4", "p4_49744_20", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 攻击 #20（尾段高伤物理死刑交牵制）", "P4 Attack (Physical Tankbuster / High) - Feint (party physical mitigation) [finale, tank swap]")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
    }
}
