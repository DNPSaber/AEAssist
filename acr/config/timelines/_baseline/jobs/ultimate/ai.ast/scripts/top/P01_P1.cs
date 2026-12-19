using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Astrologian;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1", "p1-end");

        plan.OnPhaseEnter("p1")
            .Note("进入战斗：关闭自动治疗与地星绑定，由时间轴精确安排减伤", "On combat start: disable auto-heal & Earthly Star so timeline controls mitigation")
            .Run(DisableAutoHealAndStar);

        plan.AllowBurstWindow("p1", 4500, 24500);
        plan.HoldBurstWindow("p1-end", 0, 3384);
        plan.AllowBurstWindow("p1-end", 3384, 4586);

        plan.OnMechanic("p1_31741_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 欧米茄·开场平A死刑（交天星交错）", "P1 Attack (Physical Tankbuster / High) - Celestial Intersection (single-target shield) [opener, tank swap, 3 hits]")
            .UseCommand("mit.ally.celestial_intersection")
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_31498_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 全能之主·第一轮塔接死刑（交擢升）", "P1 Blaster (Magical Tankbuster / Lethal) - Exaltation (single-target mitigation) [2 hits]")
            .UseCommand("mit.ally.exaltation")
            .Confirm("exaltation", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_31498_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 全能之主·第二轮塔接死刑（交天星交错）", "P1 Blaster (Magical Tankbuster / Lethal) - Celestial Intersection (single-target shield) [2 hits]")
            .UseCommand("mit.ally.celestial_intersection")
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_31503_1", TimelineAnchor.Impact, leadMs: 5000, windowMs: 2000)
            .Note("P1 运动会·大功率波动炮P（激光分摊阶段交中间学派）", "P1 Condensed Wave Cannon Kyrios (Magical Raidwide / High) - Neutral Sect (party shield & healing boost) [2 hits]")
            .UseCommand("mit.party.neutral_sect")
            .Confirm("neutral-sect", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_31502_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 运动会·跟踪导弹P（连线死刑交天星交错）", "P1 Guided Missile Kyrios (Magical Tankbuster / High) - Celestial Intersection (single-target shield) [2 hits]")
            .UseCommand("mit.ally.celestial_intersection")
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_31504_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 狂暴前扩散波动炮P（点名死刑交擢升）", "P1 Diffuse Wave Cannon Kyrios (Magical Tankbuster / Lethal) - Exaltation (single-target mitigation) [2 hits]")
            .UseCommand("mit.ally.exaltation")
            .Confirm("exaltation", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_31505_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 狂暴前波动炮P（连续激光分摊交命运之轮）", "P1 Wave Cannon Kyrios (Magical Multi-Hit / Medium) - Collective Unconscious (party mitigation & regen) [3 hits]")
            .UseCommand("mit.party.collective_unconscious")
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);
    }

    private static void DisableAutoHealAndStar(in CombatFrame frame, ITimelineJobContext ctx)
    {
        ctx.ApplyMutation("mut.heal.off");
        ctx.ApplyMutation("mut.divination_star.off");
    }
}
