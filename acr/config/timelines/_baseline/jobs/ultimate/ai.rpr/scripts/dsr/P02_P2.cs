using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Reaper;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 46_317, 54_317);
        plan.AllowBurstWindow("p2", 73_845, 93_845);
        plan.AllowBurstWindow("p2", 106_317, 114_317);

        plan.OnMechanic("p2", "p2_26388_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2 暴君之瞳 #1（致命全屏AOE交神秘纹）", "P2 Eye of the Tyrant (Magical Raidwide / Lethal) - Arcane Crest (personal shield)")
            .UseCommand("mit.self.arcane_crest")
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2", "p2_26383_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 黑暗破碎冲 #2（物理分摊冲锋交牵制）", "P2 Dark Spineshatter Dive (Physical Tankbuster / Medium) - Feint (party physical mitigation)")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2", "p2_26416_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2 攻击 #2（三穿塔后死刑前开神秘纹）", "P2 attack (Magical Tankbuster / Medium) - Arcane Crest (personal shield) [4 hits]")
            .UseCommand("mit.self.arcane_crest")
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);
    }
}
