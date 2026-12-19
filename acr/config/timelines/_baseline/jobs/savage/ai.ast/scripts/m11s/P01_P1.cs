using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M11S.Astrologian;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 4500, 24500);

        plan.OnMechanic("p1_46085_1", TimelineAnchor.Impact, leadMs: 764, windowMs: 2000)
            .Note("开场平砍死刑「攻击」(Physical/High)：落地即时对当前T施放擢升", "P1 Attack (Physical Tankbuster / High) - Exaltation (single-target mitigation) [opener, tank swap, 2 hits]")
            .UseCommand("mit.ally.exaltation")
            .Confirm("exaltation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_46086_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("开场致死全屏「天顶的主宰」(Physical/Lethal)：命运之轮提供群减与HOT", "P1 Crown of Arcadia (Physical Raidwide / Lethal) - Collective Unconscious (party mitigation & regen) [opener]")
            .UseCommand("mit.party.collective_unconscious")
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_46085_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1中段平砍死刑「攻击」(Physical/High)：天星交错护盾承伤", "P1 Attack (Physical Tankbuster / High) - Celestial Intersection (single-target shield) [tank swap, 2 hits]")
            .UseCommand("mit.ally.celestial_intersection")
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_46107_1", TimelineAnchor.Impact, leadMs: 5000, windowMs: 2000)
            .Note("连续全屏AOE「重打击 / 重斩波」(Physical/High)：中间学派铺设群盾覆盖双段AOE", "P1 Heavy Weight (Physical Raidwide / High) - Neutral Sect (party shield & healing boost)")
            .UseCommand("mit.party.neutral_sect")
            .Confirm("neutral-sect", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_46085_4", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .Note("P1尾段平砍「攻击」(Physical/Low)：擢升减伤过渡转场", "P1 Attack (Physical Tankbuster / Low) - Exaltation (single-target mitigation) [finale, 2 hits]")
            .UseCommand("mit.ally.exaltation")
            .Confirm("exaltation", timeoutMs: 4000, phaseBound: true);
    }
}
