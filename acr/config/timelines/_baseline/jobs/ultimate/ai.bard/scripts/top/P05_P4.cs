using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Bard;

public sealed class P05_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.OnMechanic("p4_31612_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 蓝屏（进P5转场前致命AOE交大地神增疗）", "P4 Blue Screen (Magical Raidwide / Lethal) - Nature's Minne (party healing boost) [pre-intermission]")
            .UseCommand("mit.party.natures_minne")
            .RetryUntilWindowEnd()
            .Confirm("natures-minne", timeoutMs: 4000, phaseBound: true);
    }
}
