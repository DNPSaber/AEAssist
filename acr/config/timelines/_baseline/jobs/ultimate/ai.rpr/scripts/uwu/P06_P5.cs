using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Reaper;

public sealed class P06_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 82_235, 99_023);

        plan.OnMechanic("p5", "p5_11143_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5 魔导核爆（究极开场高伤AOE交神秘纹）", "P5 Tank Purge (Magical Raidwide / High) - Arcane Crest (personal shield) [opener]")
            .UseCommand("mit.self.arcane_crest")
            .RetryUntilWindowEnd()
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5", "p5_11092_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5 一运尾段寒风之啸（致命AOE交神秘纹）", "P5 Mistral Shriek (Magical Raidwide / Lethal) - Arcane Crest (personal shield) [finale]")
            .UseCommand("mit.self.arcane_crest")
            .RetryUntilWindowEnd()
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);
    }
}
