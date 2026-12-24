using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.Astrologian;

public sealed class P07_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 70106, 90106);
        plan.AllowBurstWindow("p5", 190106, 210106);

        plan.OnMechanic("p5_9964_1", TimelineAnchor.Impact, leadMs: 5000, windowMs: 2000)
            .Note("P5 黄金巴哈·无尽顿悟（第一轮全屏AOE交中间学派）", "P5 Morn Afah (Magical Raidwide / Lethal) - Neutral Sect (party shield & healing boost)")
            .UseCommand("mit.party.neutral_sect")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p5_9962_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P5 第一轮死亡轮回（首击交擢升）", "P5 Akh Morn (Magical Tankbuster / Lethal) - Exaltation (single-target mitigation)")
            .UseCommand("mit.ally.exaltation")
            .RetryUntilWindowEnd()
            .Confirm("exaltation", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_9962_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 第二轮死亡轮回（交天星交错）", "P5 Akh Morn (Magical Tankbuster / Lethal) - Celestial Intersection (single-target shield) [tank swap]")
            .UseCommand("mit.ally.celestial_intersection")
            .RetryUntilWindowEnd()
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_9964_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 第二轮无尽顿悟（交命运之轮）", "P5 Morn Afah (Magical Raidwide / Lethal) - Collective Unconscious (party mitigation & regen)")
            .UseCommand("mit.party.collective_unconscious")
            .RetryUntilWindowEnd()
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_9962_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P5 第三轮死亡轮回（交擢升）", "P5 Akh Morn (Magical Tankbuster / High) - Exaltation (single-target mitigation) [tank swap]")
            .UseCommand("mit.ally.exaltation")
            .RetryUntilWindowEnd()
            .Confirm("exaltation", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_9963_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 第三轮死亡轮回·二段（交天星交错）", "P5 Akh Morn (Magical Tankbuster / High) - Celestial Intersection (single-target shield) [tank swap, 4 hits]")
            .UseCommand("mit.ally.celestial_intersection")
            .RetryUntilWindowEnd()
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_9964_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 第四轮无尽顿悟（交命运之轮）", "P5 Morn Afah (Magical Raidwide / Lethal) - Collective Unconscious (party mitigation & regen)")
            .UseCommand("mit.party.collective_unconscious")
            .RetryUntilWindowEnd()
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_9963_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 第四轮死亡轮回·二段（交天星交错）", "P5 Akh Morn (Magical Tankbuster / Medium) - Celestial Intersection (single-target shield) [3 hits]")
            .UseCommand("mit.ally.celestial_intersection")
            .RetryUntilWindowEnd()
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);
    }
}
