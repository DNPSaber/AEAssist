using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Reaper;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.HoldBurstWindow("p2", 0, 3_384);
        plan.AllowBurstWindow("p2", 3_384, 23_384);
        plan.AllowBurstWindow("p2", 123_384, 139_313);

        plan.OnMechanic("p2", "p2_31538_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2 欧米茄陨石流星（致命多段分摊交神秘纹）", "P2 Optimized Meteor (Magical Multi-Hit / Lethal) - Arcane Crest (personal shield) [3 hits]")
            .UseCommand("mit.self.arcane_crest")
            .RetryUntilWindowEnd()
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);
    }
}
