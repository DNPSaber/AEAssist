using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M9S.Gunbreaker;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 60866, 75866);

        plan.OnMechanic("p2_47048_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("攻击 (死刑魔法/低伤) · 刚玉之心", "P2 Attack (Magical Tankbuster / Low) - Heart of Corundum (personal mitigation) [3 hits]")
            .UseCommand("mit.self.heart_of_corundum")
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);
    }
}
