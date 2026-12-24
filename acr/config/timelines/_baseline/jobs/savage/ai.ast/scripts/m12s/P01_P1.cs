using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M12S.Astrologian;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 4500, 24500);
        plan.AllowBurstWindow("p1", 124500, 144500);

        plan.OnMechanic("p1_46295_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("开场致死全屏「补天之手」(Magical/Lethal)：命运之轮提供群减与HOT", "P1 The Fixer (Magical Raidwide / Lethal) - Collective Unconscious (party mitigation & regen) [opener]")
            .UseCommand("mit.party.collective_unconscious")
            .RetryUntilWindowEnd()
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_46230_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("连段死刑首击「致命灾变」(Magical/High)：天星交错护盾承伤", "P1 Mortal Slayer (Magical Tankbuster / High) - Celestial Intersection (single-target shield) [2 hits]")
            .UseCommand("mit.ally.celestial_intersection")
            .RetryUntilWindowEnd()
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_46232_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("连段死刑终击「致命灾变」(Magical/Lethal)：擢升覆盖高额魔法死刑", "P1 Mortal Slayer (Magical Tankbuster / Lethal) - Exaltation (single-target mitigation) [2 hits]")
            .UseCommand("mit.ally.exaltation")
            .RetryUntilWindowEnd()
            .Confirm("exaltation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_46254_1", TimelineAnchor.Impact, leadMs: 5000, windowMs: 2000)
            .Note("致死级全屏大招「细胞轰炸」(Magical/Lethal)：中间学派提前铺设强效群盾", "P1 Fourth-wall Fusion (Magical Raidwide / Lethal) - Neutral Sect (party shield & healing boost)")
            .UseCommand("mit.party.neutral_sect")
            .RetryUntilWindowEnd()
            .Confirm("neutral-sect", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_46294_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("细胞轰炸后致死死刑「脏腑爆裂」(Magical/Lethal)：天星交错护盾稳血", "P1 Visceral Burst (Magical Tankbuster / Lethal) - Celestial Intersection (single-target shield) [2 hits]")
            .UseCommand("mit.ally.celestial_intersection")
            .RetryUntilWindowEnd()
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_46295_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("二轮致死全屏「补天之手」(Magical/Lethal)：命运之轮开启群体减伤", "P1 The Fixer (Magical Raidwide / Lethal) - Collective Unconscious (party mitigation & regen)")
            .UseCommand("mit.party.collective_unconscious")
            .RetryUntilWindowEnd()
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_46260_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("细胞变异连段首击「细胞爆炸」(Magical/High)：擢升覆盖高伤魔法死刑", "P1 Dramatic Lysis (Magical Tankbuster / High) - Exaltation (single-target mitigation) [2 hits]")
            .UseCommand("mit.ally.exaltation")
            .RetryUntilWindowEnd()
            .Confirm("exaltation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_46260_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("细胞变异连段二击「细胞爆炸」(Magical/High)：天星交错护盾承伤", "P1 Dramatic Lysis (Magical Tankbuster / High) - Celestial Intersection (single-target shield) [2 hits]")
            .UseCommand("mit.ally.celestial_intersection")
            .RetryUntilWindowEnd()
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);
    }
}
