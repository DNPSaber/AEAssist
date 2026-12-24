using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.BlackMage;

public sealed class P05_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.OnMechanic("p4_31612_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 蓝屏（转场致命AOE开魔罩自保）", "P4 Blue Screen (Magical Raidwide / Lethal) - Manaward (personal shield) [intermission]")
            .UseCommand("mit.self.manaward")
            .RetryUntilWindowEnd();
    }
}
