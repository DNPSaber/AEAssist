using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.WhiteMage;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.HoldBurstWindow("p3", 64618, 84311);

        plan.OnMechanic("p3_26811_1", TimelineAnchor.Impact, leadMs: 1114, windowMs: 2000)
            .Note("P3 龙眼开场平砍（死刑交神祝祷）", "P3 attack (Physical Tankbuster / High) - Divine Benison (single-target shield) [opener, tank swap, 4 hits]")
            .UseCommand("mit.ally.benison");
        plan.OnMechanic("p3_26810_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 苦闷怒嚎（开场全屏AOE交节制）", "P3 Resentment (Magical Raidwide / High) - Temperance (party mitigation & healing boost) [opener]")
            .UseCommand("mit.party.temperance");
        plan.OnMechanic("p3_26815_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P3 耀星（多段分摊AOE交全大赦）", "P3 Flare Star (Magical Multi-Hit / High) - Plenary Indulgence (party AoE heal boost) [2 hits]")
            .UseCommand("mit.party.plenary");
        plan.OnMechanic("p3_26820_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P3 幻象冲1（双T死刑交水流幕）", "P3 Mirage Dive (Physical Tankbuster / High) - Aquaveil (single-target mitigation) [3 hits]")
            .UseCommand("mit.ally.aquaveil");
        plan.OnMechanic("p3_26820_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P3 幻象冲2（双T死刑交神祝祷）", "P3 Mirage Dive (Physical Tankbuster / High) - Divine Benison (single-target shield) [2 hits]")
            .UseCommand("mit.ally.benison");
    }
}
