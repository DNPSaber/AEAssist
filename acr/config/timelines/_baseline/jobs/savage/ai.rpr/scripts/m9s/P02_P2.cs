using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M9S.Reaper;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 60866, 80866);

        plan.OnMechanic("p2_45926_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("施虐的尖啸 (全屏魔法高伤) → 神秘纹护盾与群体回血", "P2 Sadistic Screech (Magical Raidwide / High) - Arcane Crest (personal shield)")
            .UseCommand("mit.self.arcane_crest")
            .RetryUntilWindowEnd()
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);
    }
}
