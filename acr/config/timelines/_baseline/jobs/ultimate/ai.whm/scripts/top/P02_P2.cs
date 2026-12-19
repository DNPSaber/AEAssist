using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.WhiteMage;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.HoldBurstWindow("p2", 0, 3384);
        plan.AllowBurstWindow("p2", 3384, 18384);
        plan.AllowBurstWindow("p2", 123384, 138384);

        plan.OnMechanic("p2_32362_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P2 双体开场太阳射线（致命死刑交神祝祷）", "P2 Solar Ray (Magical Tankbuster / Lethal) - Divine Benison (single-target shield) [opener]")
            .UseCommand("mit.ally.benison");
        plan.OnMechanic("p2_31743_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P2 运动会后双体平砍（高伤死刑交水流幕）", "P2 Attack (Magical Tankbuster / High) - Aquaveil (single-target mitigation) [tank swap, 5 hits]")
            .UseCommand("mit.ally.aquaveil");
        plan.OnMechanic("p2_31742_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P2 运动会后双体平砍（高伤死刑交神祝祷）", "P2 Attack (Physical Tankbuster / High) - Divine Benison (single-target shield) [tank swap]")
            .UseCommand("mit.ally.benison");
        plan.OnMechanic("p2_31528_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P2 盾连击S（二运前死刑交神祝祷）", "P2 Beyond Defense (Physical Tankbuster / Low) - Divine Benison (single-target shield)")
            .UseCommand("mit.ally.benison");
        plan.OnMechanic("p2_31538_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 欧米茄陨石流星（致命多段AOE交节制覆盖宇宙记忆）", "P2 Optimized Meteor (Magical Multi-Hit / Lethal) - Temperance (party mitigation & healing boost) [3 hits]")
            .UseCommand("mit.party.temperance");
    }
}
