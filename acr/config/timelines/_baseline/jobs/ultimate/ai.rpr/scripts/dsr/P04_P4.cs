using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Reaper;

public sealed class P04_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4", "p4-end", "p5");

        plan.HoldBurstWindow("p4", 0, 446);
        plan.AllowBurstWindow("p4", 446, 20_446);
        plan.AllowBurstWindow("p4", 25_371, 33_371);

        plan.OnMechanic("p5", "p5_25316_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P4 纯洁心灵（救奥尔什方前致命全屏AOE交神秘纹）", "P4 Pure of Heart (Magical Raidwide / Lethal) - Arcane Crest (personal shield)")
            .UseCommand("mit.self.arcane_crest")
            .RetryUntilWindowEnd()
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);
    }
}
