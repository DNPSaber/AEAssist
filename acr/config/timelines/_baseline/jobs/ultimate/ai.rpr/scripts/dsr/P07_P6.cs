using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Reaper;

public sealed class P07_P6Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p6");

        plan.AllowBurstWindow("p6", 31_927, 51_927);
        plan.AllowBurstWindow("p6", 116_852, 124_852);
        plan.AllowBurstWindow("p6", 151927, 158970);

        plan.OnMechanic("p6", "p6_27970_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P6 无尽轮回 #1（双龙吐息致命全屏分摊交神秘纹）", "P6 Akh Afah (Magical Raidwide / Lethal) - Arcane Crest (personal shield)")
            .UseCommand("mit.self.arcane_crest")
            .RetryUntilWindowEnd()
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6", "p6_27974_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P6 死亡轮回（高伤全屏连击交神秘纹）", "P6 Akh Morn (Magical Raidwide / High) - Arcane Crest (personal shield)")
            .UseCommand("mit.self.arcane_crest")
            .RetryUntilWindowEnd()
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6", "p6_27967_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P6 圣力俯冲（双龙俯冲致命AOE交神秘纹）", "P6 Cauterize (Magical Raidwide / Lethal) - Arcane Crest (personal shield)")
            .UseCommand("mit.self.arcane_crest")
            .RetryUntilWindowEnd()
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);
    }
}
