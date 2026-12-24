using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.Reaper;

public sealed class P05_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 32_347, 40_347);
        plan.HoldBurstWindow("p3", 92_347, 112_517);
        plan.AllowBurstWindow("p3", 121991, 132517);
        plan.AllowBurstWindow("p3", 212347, 218923);
        plan.AllowBurstWindow("p3", 238260, 245585);

        plan.OnMechanic("p3", "p3_9950_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P3 百万核爆 #1（黑炎前高伤全屏交神秘纹）", "P3 Megaflare (Magical Raidwide / High) - Arcane Crest (personal shield)")
            .UseCommand("mit.self.arcane_crest")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3", "p3_9941_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 夷为平地 #2（致命物理死刑交牵制）", "P3 Flatten (Physical Tankbuster / Lethal) - Feint (party physical mitigation) [tank swap]")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_9942_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P3 十亿核爆 #1（黑炎落地致命AOE交神秘纹）", "P3 Gigaflare (Magical Raidwide / Lethal) - Arcane Crest (personal shield) [post-retarget]")
            .UseCommand("mit.self.arcane_crest")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3", "p3_9942_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P3 十亿核爆 #2（厄运流转落地致命AOE交神秘纹）", "P3 Gigaflare (Magical Raidwide / Lethal) - Arcane Crest (personal shield) [post-retarget]")
            .UseCommand("mit.self.arcane_crest")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3", "p3_9941_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 夷为平地 #3（致命物理死刑交牵制）", "P3 Flatten (Physical Tankbuster / Lethal) - Feint (party physical mitigation) [tank swap]")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_9942_4", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P3 十亿核爆 #4（群龙八重奏前致命AOE交神秘纹）", "P3 Gigaflare (Magical Raidwide / Lethal) - Arcane Crest (personal shield) [2 hits]")
            .UseCommand("mit.self.arcane_crest")
            .RetryUntilWindowEnd()
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_9941_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 夷为平地 #4（致命物理死刑交牵制）", "P3 Flatten (Physical Tankbuster / Lethal) - Feint (party physical mitigation)")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
    }
}
