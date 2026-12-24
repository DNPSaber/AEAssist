using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M10S.Astrologian;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 4500, 24500);

        plan.OnMechanic("p1_46518_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1致死死刑「炽焰冲击」(Physical/Lethal)：对目标T施放擢升减伤回血", "P1 Hot Impact (Physical Tankbuster / Lethal) - Exaltation (single-target mitigation)")
            .UseCommand("mit.ally.exaltation")
            .RetryUntilWindowEnd()
            .Confirm("exaltation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_46525_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("连续魔法死刑「浪顶炽火」(Magical/High)：天星交错接续承伤", "P1 Flame Floater (Magical Tankbuster / High) - Celestial Intersection (single-target shield)")
            .UseCommand("mit.ally.celestial_intersection")
            .RetryUntilWindowEnd()
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_46529_1", TimelineAnchor.Impact, leadMs: 5000, windowMs: 2000)
            .Note("多段分摊「空中旋火」(Magical/Medium)：中间学派铺设群盾覆盖中后段", "P1 Alley-oop Inferno (Magical Multi-Hit / Medium) - Neutral Sect (party shield & healing boost) [8 hits]")
            .UseCommand("mit.party.neutral_sect")
            .RetryUntilWindowEnd()
            .Confirm("neutral-sect", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_46538_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("全屏AOE「火浪回切」(Magical/High)：命运之轮提供群减与HOT", "P1 Cutback Blaze (Magical Raidwide / High) - Collective Unconscious (party mitigation & regen)")
            .UseCommand("mit.party.collective_unconscious")
            .RetryUntilWindowEnd()
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);
    }
}
