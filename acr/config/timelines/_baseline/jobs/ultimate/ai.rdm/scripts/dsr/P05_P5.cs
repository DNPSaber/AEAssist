using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.RedMage;

public sealed class P05_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 82362, 92170);

        plan.OnMechanic("p5_25542_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 至天风枪·古代爆震（落地致命AOE交抗魔振奋）", "P5 Ancient Quaga (Magical Raidwide / Lethal) - Magick Barrier (party magic mitigation & heal boost) [post-retarget]")
            .UseCommand("mit.party.magick_barrier")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p5_25542_2", TimelineAnchor.Impact, leadMs: 0, windowMs: 2000)
            .Note("P5 至天死刻·古代爆震（落地致命AOE交昏乱）", "P5 Ancient Quaga (Magical Raidwide / Lethal) - Addle (party magic mitigation) [post-retarget]")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd();
    }
}
