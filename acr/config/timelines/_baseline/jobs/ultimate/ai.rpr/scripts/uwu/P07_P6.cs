using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Reaper;

public sealed class P07_P6Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p6");

        plan.AllowBurstWindow("p6", 0, 3_212);
        plan.AllowBurstWindow("p6", 50_029, 57_928);

        plan.OnMechanic("p6", "p6_11143_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P6 二运魔导核爆（高伤全屏AOE交神秘纹）", "P6 Tank Purge (Magical Raidwide / High) - Arcane Crest (personal shield)")
            .UseCommand("mit.self.arcane_crest")
            .RetryUntilWindowEnd()
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);
    }
}
