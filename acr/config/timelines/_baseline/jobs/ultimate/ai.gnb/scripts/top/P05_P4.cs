using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Gunbreaker;

public sealed class P05_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 22_555, 30_555);

        plan.OnMechanic("p4", "p4_31612_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 蓝屏（转场前致命魔法AOE交光之心）", "P4 Blue Screen (Magical Raidwide / Lethal) - Heart of Light (party magic mitigation) [pre-intermission]")
            .UseCommand("mit.party.heart_of_light")
            .RetryUntilWindowEnd();
    }
}
