using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Astrologian;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.OnPhaseEnter("p1")
            .Note("进入战斗：关闭自动治疗与地星绑定，由时间轴精确安排减伤", "On combat start: disable auto-heal & Earthly Star so timeline controls mitigation")
            .Run(DisableAutoHealAndStar);

        plan.AllowBurstWindow("p1", 4500, 24500);
        plan.HoldBurstWindow("p1", 101891, 152528);
        plan.AllowBurstWindow("p1", 152528, 172528);

        plan.OnMechanic("p1_25531_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 骑神托尔丹·开场平A死刑（交擢升）", "P1 attack (Physical Tankbuster / High) - Exaltation (single-target mitigation) [opener, tank swap, 2 hits]")
            .UseCommand("mit.ally.exaltation")
            .Confirm("exaltation", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_25541_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 阿斯卡隆之威（开场顺劈死刑交天星交错）", "P1 Ascalon's Might (Physical Tankbuster / High) - Celestial Intersection (single-target shield) [opener, tank swap, 3 hits]")
            .UseCommand("mit.ally.celestial_intersection")
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_25565_1", TimelineAnchor.Impact, leadMs: 5000, windowMs: 2000)
            .Note("P1 雷枪·穿天（分摊致命连击交中间学派）", "P1 Skyward Leap (Magical Multi-Hit / Lethal) - Neutral Sect (party shield & healing boost) [3 hits]")
            .UseCommand("mit.party.neutral_sect");

        plan.OnMechanic("p1_25551_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 雷枪·邪龙魔炎（全屏AOE交命运之轮）", "P1 the Dragon's Rage (Magical Raidwide / Lethal) - Collective Unconscious (party mitigation & regen)")
            .UseCommand("mit.party.collective_unconscious");

        plan.OnMechanic("p1_25299_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 雷枪·圣光剑舞（连击死刑交天星交错）", "P1 Holy Bladedance (Physical Tankbuster / High) - Celestial Intersection (single-target shield) [tank swap, 5 hits]")
            .UseCommand("mit.ally.celestial_intersection");

        plan.OnMechanic("p1_25542_1", TimelineAnchor.Impact, leadMs: 4000, windowMs: 2000)
            .Note("P1 古代爆震（雷枪落地致命AOE交大宇宙）", "P1 Ancient Quaga (Magical Raidwide / Lethal) - Macrocosmos (party damage-revert heal) [post-retarget]")
            .UseCommand("mit.party.macrocosmos");

        plan.OnMechanic("p1_25531_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 天踵前平A死刑（交天星交错第二层）", "P1 attack (Physical Tankbuster / High) - Celestial Intersection (single-target shield) [tank swap]")
            .UseCommand("mit.ally.celestial_intersection")
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_25543_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 天踵（换T致命死刑交擢升）", "P1 Heavenly Heel (Physical Tankbuster / Lethal) - Exaltation (single-target mitigation) [tank swap]")
            .UseCommand("mit.ally.exaltation")
            .Confirm("exaltation", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_25553_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 圣杖·龙眼之邪（陨石阶段死刑交天星交错）", "P1 the Dragon's Gaze (Magical Tankbuster / Low) - Celestial Intersection (single-target shield)")
            .UseCommand("mit.ally.celestial_intersection");

        plan.OnMechanic("p1_25308_1", TimelineAnchor.Start, leadMs: 0, windowMs: 6500)
            .Note("P1 圣杖·坚定信仰（远离骑士时防击退）", "P1 Faith Unmoving (prevent knockback away from the knight)")
            .Poll(TryPreventFaithUnmovingKnockback);

        plan.OnMechanic("p1_25534_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 万物终结（托尔丹转场致命AOE交命运之轮）", "P1 Ultimate End (Magical Raidwide / Lethal) - Collective Unconscious (party mitigation & regen) [intermission]")
            .UseCommand("mit.party.collective_unconscious")
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_26377_1", TimelineAnchor.Impact, leadMs: 5000, windowMs: 2000)
            .Note("P1 灭绝之诗（尼德霍格登场致命AOE交中间学派）", "P1 Final Chorus (Magical Raidwide / Lethal) - Neutral Sect (party shield & healing boost)")
            .UseCommand("mit.party.neutral_sect")
            .Confirm("neutral-sect", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_26416_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 邪龙登场后死刑（交擢升）", "P1 attack (Magical Tankbuster / High) - Exaltation (single-target mitigation) [tank swap, 3 hits]")
            .UseCommand("mit.ally.exaltation")
            .Confirm("exaltation", timeoutMs: 4000, phaseBound: true);
    }

    private static void DisableAutoHealAndStar(in CombatFrame frame, ITimelineJobContext ctx)
    {
        ctx.ApplyMutation("mut.heal.off");
        ctx.ApplyMutation("mut.divination_star.off");
    }

    private static bool TryPreventFaithUnmovingKnockback(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.GetDistantCastRemainingMs(12602, 25308, 4f) is not (> 650 and <= 2500))
            return false;

        ctx.InvokeCommand("util.anti_kb");
        return true;
    }
}
