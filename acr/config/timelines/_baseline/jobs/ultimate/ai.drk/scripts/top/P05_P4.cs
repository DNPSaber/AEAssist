using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.DarkKnight;

public sealed class P05_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 22555, 30555);

        plan.OnMechanic("p4_31612_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 蓝屏（不可选中转场致命魔法AOE交暗黑布道）", "P4 Blue Screen (Magical Raidwide / Lethal) - Dark Missionary (party magic mitigation) [intermission]")
            .UseCommand("mit.party.dark_missionary")
            .RetryUntilWindowEnd();
    }
}
