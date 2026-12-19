using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex74.Reaper;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 0, 5852);

        plan.OnMechanic("p2_45716_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("死刑攻击 (魔法低伤 · 神秘纹护盾)", "P2 unknown_b294 (Magical Tankbuster / Low) - Arcane Crest (personal shield) [2 hits]")
            .UseCommand("mit.self.arcane_crest")
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);
    }
}
