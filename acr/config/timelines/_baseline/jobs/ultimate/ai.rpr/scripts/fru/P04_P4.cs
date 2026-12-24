using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Fru.Reaper;

public sealed class P04_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4", "p4-end");

        plan.AllowBurstWindow("p4", 11_808, 31_808);
        plan.AllowBurstWindow("p4", 64_068, 72_068);
        plan.HoldBurstWindow("p4", 104_891, 153_733);
        plan.AllowBurstWindow("p4", 153_733, 160_516);

        plan.OnMechanic("p4", "p4_40239_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P4 光与暗的龙诗（致命全屏AOE交神秘纹）", "P4 Darklit Dragonsong (Magical Raidwide / Lethal) - Arcane Crest (personal shield)")
            .UseCommand("mit.self.arcane_crest")
            .RetryUntilWindowEnd()
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4", "p4_40284_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 真夜舞蹈（致命物理死刑交牵制）", "P4 Somber Dance (Physical Tankbuster / Lethal) - Feint (party physical mitigation)")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4", "p4_40298_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P4 时间结晶（上天前致命全屏AOE交神秘纹）", "P4 Crystallize Time (Magical Raidwide / Lethal) - Arcane Crest (personal shield)")
            .UseCommand("mit.self.arcane_crest")
            .RetryUntilWindowEnd()
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4", "p4_40250_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P4 无尽顿悟 #2（落地致命全屏AOE交神秘纹）", "P4 Morn Afah (Magical Raidwide / Lethal) - Arcane Crest (personal shield) [post-retarget]")
            .UseCommand("mit.self.arcane_crest")
            .RetryUntilWindowEnd()
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);
    }
}
