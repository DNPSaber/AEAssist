using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.RedMage;

public sealed class P05_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 22555, 30555);

        plan.OnMechanic("p4_31612_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 蓝屏（转P5前致命AOE交抗魔振奋）", "P4 Blue Screen (Magical Raidwide / Lethal) - Magick Barrier (party magic mitigation & heal boost)")
            .UseCommand("mit.party.magick_barrier")
            .RetryUntilWindowEnd();
    }
}
