using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Tea.Reaper;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 32_805, 40_805);
        plan.AllowBurstWindow("p2", 92_805, 112_805);

        plan.OnMechanic("p2", "p2_18487_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2 光子炮 #1（致命多段分摊交神秘纹）", "P2 Photon (Magical Multi-Hit / Lethal) - Arcane Crest (personal shield) [8 hits]")
            .UseCommand("mit.self.arcane_crest")
            .RetryUntilWindowEnd()
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2", "p2_18496_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2 冲击波 #2（高伤全屏AOE交神秘纹）", "P2 Crashing Wave (Magical Raidwide / High) - Arcane Crest (personal shield)")
            .UseCommand("mit.self.arcane_crest")
            .RetryUntilWindowEnd()
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2", "p2_18487_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2 光子炮 #2（高伤AOE前开神秘纹）", "P2 Photon (Magical Tankbuster / High) - Arcane Crest (personal shield) [2 hits]")
            .UseCommand("mit.self.arcane_crest")
            .RetryUntilWindowEnd()
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2", "p2_18503_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 双重火箭飞拳（致命物理死刑交牵制）", "P2 Double Rocket Punch (Physical Tankbuster / Lethal) - Feint (party physical mitigation)")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
    }
}
