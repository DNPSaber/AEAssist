using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Tea.Reaper;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.OnMechanic("p3", "p3_19072_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P3 神罚射线（时停后致命死刑前开神秘纹）", "P3 Chastening Heat (Magical Tankbuster / Lethal) - Arcane Crest (personal shield) [tank swap]")
            .UseCommand("mit.self.arcane_crest")
            .RetryUntilWindowEnd()
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);
    }
}
