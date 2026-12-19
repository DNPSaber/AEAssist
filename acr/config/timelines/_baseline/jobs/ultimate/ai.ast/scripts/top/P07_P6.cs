using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Astrologian;

public sealed class P07_P6Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p6");

        plan.AllowBurstWindow("p6", 40381, 60381);
        plan.AllowBurstWindow("p6", 160381, 178147);
        plan.HoldBurstWindow("p6", 241126, 245884);

        plan.OnMechanic("p6_32788_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 代码：＊能＊（西格玛）（全屏致命AOE交命运之轮）", "P5 Run: ****mi* (Sigma Version) (Magical Raidwide / Lethal) - Collective Unconscious (party mitigation & regen)")
            .UseCommand("mit.party.collective_unconscious")
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_31602_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 西格玛·超能脉冲（击退前后点名高伤交天星交错）", "P5 Hyper Pulse (Magical Tankbuster / High) - Celestial Intersection (single-target shield) [2 hits]")
            .UseCommand("mit.ally.celestial_intersection");

        plan.OnMechanic("p6_31493_1", TimelineAnchor.Impact, leadMs: 5000, windowMs: 2000)
            .Note("P5 西格玛·清除记忆污染S（上天激光阶段交中间学派）", "P5 Storage Violation (Magical Raidwide / Medium) - Neutral Sect (party shield & healing boost) [2 hits]")
            .UseCommand("mit.party.neutral_sect");

        plan.OnMechanic("p6_33197_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P5 西格玛后·太阳射线（第一段死刑交擢升）", "P5 Solar Ray (Magical Tankbuster / Lethal) - Exaltation (single-target mitigation) [tank swap]")
            .UseCommand("mit.ally.exaltation")
            .Confirm("exaltation", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_31490_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 西格玛后·太阳射线（第二段死刑交天星交错）", "P5 Solar Ray (Magical Tankbuster / Lethal) - Celestial Intersection (single-target shield) [tank swap]")
            .UseCommand("mit.ally.celestial_intersection")
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_31746_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 西格玛后·平A死刑（交天星交错第二层）", "P5 Attack (Magical Tankbuster / High) - Celestial Intersection (single-target shield) [tank swap, 2 hits]")
            .UseCommand("mit.ally.celestial_intersection")
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_32789_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 代码：＊能＊（欧米茄）（全屏致命AOE交命运之轮）", "P5 Run: ****mi* (Omega Version) (Magical Raidwide / Lethal) - Collective Unconscious (party mitigation & regen)")
            .UseCommand("mit.party.collective_unconscious")
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_33040_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 欧米茄·你好远处世界（上天点名高伤交天星交错）", "P5 Hello, Distant World (Magical Tankbuster / High) - Celestial Intersection (single-target shield)")
            .UseCommand("mit.ally.celestial_intersection");

        plan.OnMechanic("p6_33197_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P5 欧米茄后·太阳射线（第一段死刑交擢升）", "P5 Solar Ray (Magical Tankbuster / Lethal) - Exaltation (single-target mitigation) [tank swap]")
            .UseCommand("mit.ally.exaltation")
            .Confirm("exaltation", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_31490_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 欧米茄后·太阳射线（第二段死刑交天星交错）", "P5 Solar Ray (Magical Tankbuster / Lethal) - Celestial Intersection (single-target shield) [tank swap]")
            .UseCommand("mit.ally.celestial_intersection")
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_32626_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 欧米茄·盲信（转P6前全屏高伤交命运之轮）", "P5 Blind Faith (Magical Raidwide / High) - Collective Unconscious (party mitigation & regen)")
            .UseCommand("mit.party.collective_unconscious");
    }
}
