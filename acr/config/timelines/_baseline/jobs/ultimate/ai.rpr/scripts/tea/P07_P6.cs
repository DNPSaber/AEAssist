using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Tea.Reaper;

public sealed class P07_P6Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p6");

        plan.HoldBurstWindow("p6", 6_670, 77_913);
        plan.AllowBurstWindow("p6", 77_913, 97_913);
        plan.AllowBurstWindow("p6", 134_579, 142_579);
        plan.AllowBurstWindow("p6", 197_913, 217_913);
        plan.AllowBurstWindow("p6", 317_913, 337_913);
        plan.AllowBurstWindow("p6", 374_579, 382_579);

        plan.OnMechanic("p6", "p6_19083_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P6 攻击 #2（静止命令后开神秘纹自保）", "P6 Attack (Physical Tankbuster / Medium) - Arcane Crest (personal shield) [2 hits]")
            .UseCommand("mit.self.arcane_crest")
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6", "p6_18579_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P6 加重诛罚 #1（高伤分摊死刑开神秘纹）", "P6 Ordained Capital Punishment (Magical Tankbuster / High) - Arcane Crest (personal shield) [tank swap, 3 hits]")
            .UseCommand("mit.self.arcane_crest")
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6", "p6_19083_7", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 攻击 #7（未来观测β后物理死刑交牵制）", "P6 Attack (Physical Tankbuster / Low) - Feint (party physical mitigation) [3 hits]")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6", "p6_18580_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P6 株连 #1（圣魂致命全屏AOE交神秘纹）", "P6 Irresistible Grace (Magical Raidwide / Lethal) - Arcane Crest (personal shield)")
            .UseCommand("mit.self.arcane_crest")
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6", "p6_18580_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P6 株连 #2（终段致命全屏AOE交神秘纹）", "P6 Irresistible Grace (Magical Raidwide / Lethal) - Arcane Crest (personal shield)")
            .UseCommand("mit.self.arcane_crest")
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);
    }
}
