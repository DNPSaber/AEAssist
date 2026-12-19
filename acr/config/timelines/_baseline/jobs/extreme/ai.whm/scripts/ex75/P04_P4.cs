using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex75.WhiteMage;

public sealed class P04_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 50030, 65030);

        plan.OnMechanic("p4_49985_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("聚能波动死刑：神祝祷单保坦克", "P4 Passage of Naught (Magical Tankbuster / Medium) - Aquaveil (single-target mitigation)")
            .UseCommand("mit.ally.aquaveil");
        plan.OnMechanic("p4_49937_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("终盘平砍死刑：神赐之息预铺护盾", "P4 Attack (Magical Tankbuster / Medium) - Divine Benison (single-target shield) [finale, 2 hits]")
            .UseCommand("mit.ally.benison");
    }
}
