using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex74.WhiteMage;

public sealed class P04_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 0, 5088);

        plan.OnMechanic("p4_45716_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("脱轨攻势死刑：神赐之息预铺护盾", "P4 unknown_b294 (Magical Tankbuster / Low) - Divine Benison (single-target shield)")
            .UseCommand("mit.ally.benison");
        plan.OnMechanic("p4_45715_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("雷电爆发致命死刑：神祝祷单保", "P4 Lightning Burst (Magical Tankbuster / Lethal) - Aquaveil (single-target mitigation) [2 hits]")
            .UseCommand("mit.ally.aquaveil");
    }
}
