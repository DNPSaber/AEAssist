using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M10S.Astrologian;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 29886, 49886);

        plan.OnMechanic("p2_46540_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("深蓝击退机制「惊涛骇浪」(Knockback/Medium)：开启沉稳咏唱防击退", "P2 Sick Swell (Magical Knockback / Medium) - Surecast (knockback immunity)")
            .UseCommand("util.anti_kb");
        plan.OnMechanic("p2_44486_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("致死级死刑「深海冲击」(Physical/Lethal)：对目标T施放擢升减伤", "P2 Deep Impact (Physical Tankbuster / Lethal) - Exaltation (single-target mitigation)")
            .UseCommand("mit.ally.exaltation")
            .Confirm("exaltation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_46521_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2爆发期全屏AOE「斗志昂扬」(Magical/Medium)：命运之轮群减缓回", "P2 Divers' Dare (Magical Raidwide / Medium) - Collective Unconscious (party mitigation & regen)")
            .UseCommand("mit.party.collective_unconscious")
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_48640_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("深蓝平砍死刑「攻击」(Physical/High)：天星交错护盾承伤", "P2 Attack (Physical Tankbuster / High) - Celestial Intersection (single-target shield) [tank swap, 2 hits]")
            .UseCommand("mit.ally.celestial_intersection")
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_47050_1", TimelineAnchor.Impact, leadMs: 5000, windowMs: 2000)
            .Note("致死级全屏大伤害「极限炫技」(Magical/Lethal)：中间学派强效群盾护航（BOSS上天阶段提前队列）", "P2 Xtreme Spectacular (Magical Raidwide / Lethal) - Neutral Sect (party shield & healing boost)")
            .UseCommand("mit.party.neutral_sect");
    }
}
