using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex74.WhiteMage;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.OnMechanic("p2_45716_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("炮塔交叉尾段死刑：神赐之息单保", "P2 unknown_b294 (Magical Tankbuster / Low) - Divine Benison (single-target shield) [finale]")
            .UseCommand("mit.ally.benison");
    }
}
