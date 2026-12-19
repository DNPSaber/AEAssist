using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.WhiteMage;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1", "p1-end");

        plan.AllowBurstWindow("p1", 5000, 20000);
        plan.HoldBurstWindow("p1-end", 0, 3384);
        plan.AllowBurstWindow("p1-end", 3384, 4586);

        plan.OnMechanic("p1_31741_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 欧米茄开场平砍（死刑保护交神祝祷）", "P1 Attack (Physical Tankbuster / High) - Divine Benison (single-target shield) [opener, tank swap, 3 hits]")
            .UseCommand("mit.ally.benison")
            .Confirm("divine-benison", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_31498_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 冲击波1（连线死刑交水流幕）", "P1 Blaster (Magical Tankbuster / Lethal) - Aquaveil (single-target mitigation) [2 hits]")
            .UseCommand("mit.ally.aquaveil");
        plan.OnMechanic("p1_31498_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 冲击波2（连线死刑交神祝祷）", "P1 Blaster (Magical Tankbuster / Lethal) - Divine Benison (single-target shield) [2 hits]")
            .UseCommand("mit.ally.benison")
            .Confirm("divine-benison", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_31503_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 全能之主大功率波动炮P（高伤AOE交节制）", "P1 Condensed Wave Cannon Kyrios (Magical Raidwide / High) - Temperance (party mitigation & healing boost) [2 hits]")
            .UseCommand("mit.party.temperance")
            .Confirm("temperance", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_31502_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 跟踪导弹P（分摊期高伤死刑交神祝祷）", "P1 Guided Missile Kyrios (Magical Tankbuster / High) - Divine Benison (single-target shield) [2 hits]")
            .UseCommand("mit.ally.benison")
            .Confirm("divine-benison", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_31504_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 慢击杀扩散波动炮P（致命死刑交水流幕）", "P1 Diffuse Wave Cannon Kyrios (Magical Tankbuster / Lethal) - Aquaveil (single-target mitigation) [2 hits]")
            .UseCommand("mit.ally.aquaveil");
        plan.OnMechanic("p1_31505_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 慢击杀波动炮P（多段AOE交全大赦）", "P1 Wave Cannon Kyrios (Magical Multi-Hit / Medium) - Plenary Indulgence (party AoE heal boost) [3 hits]")
            .UseCommand("mit.party.plenary");
    }
}
