using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.Astrologian;

public sealed class P05_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 91847, 100976);
        plan.AllowBurstWindow("p3", 211847, 218923);

        plan.OnMechanic("p3_9941_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 夷为平地（起手致命死刑交天星交错）", "P3 Flatten (Physical Tankbuster / Lethal) - Celestial Intersection (single-target shield) [opener]")
            .UseCommand("mit.ally.celestial_intersection")
            .RetryUntilWindowEnd()
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_9941_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 夷为平地（进军前致命死刑交天星交错）", "P3 Flatten (Physical Tankbuster / Lethal) - Celestial Intersection (single-target shield) [tank swap]")
            .UseCommand("mit.ally.celestial_intersection")
            .RetryUntilWindowEnd()
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_9917_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 进军·热离子光束（分摊AOE交命运之轮）", "P3 Thermionic Beam (Magical Raidwide / High) - Collective Unconscious (party mitigation & regen)")
            .UseCommand("mit.party.collective_unconscious")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3_9919_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P3 进军·超新星（俯冲后残血阶段交擢升）", "P3 Hypernova (Magical Tankbuster / Low) - Exaltation (single-target mitigation) [4 hits]")
            .UseCommand("mit.ally.exaltation")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3_9942_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 进军·十亿核爆（上天转回落地致命AOE交中间学派）", "P3 Gigaflare (Magical Raidwide / Lethal) - Neutral Sect (party shield & healing boost) [post-retarget]")
            .UseCommand("mit.party.neutral_sect")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3_9940_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 核爆吐息（进军后三连吐息交天星交错）", "P3 Flare Breath (Magical Tankbuster / High) - Celestial Intersection (single-target shield) [tank swap, 3 hits]")
            .UseCommand("mit.ally.celestial_intersection")
            .RetryUntilWindowEnd()
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_9943_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 黑炎·风暴之翼（分摊后死刑连击交天星交错）", "P3 Tempest Wing (Magical Tankbuster / High) - Celestial Intersection (single-target shield)")
            .UseCommand("mit.ally.celestial_intersection")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3_9942_2", TimelineAnchor.Start, leadMs: 2000, windowMs: 2000)
            .Note("P3 黑炎·十亿核爆（落地前开大宇宙吃满双段伤害）", "P3 Gigaflare (Magical Raidwide / Lethal) - Macrocosmos (party damage-revert heal) [post-retarget]")
            .UseCommand("mit.party.macrocosmos")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3_9941_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P3 夷为平地（黑炎后致命死刑交擢升）", "P3 Flatten (Physical Tankbuster / Lethal) - Exaltation (single-target mitigation) [tank swap]")
            .UseCommand("mit.ally.exaltation")
            .RetryUntilWindowEnd()
            .Confirm("exaltation", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_9912_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 灾厄·天崩地裂（高伤转场AOE交命运之轮）", "P3 Heavensfall (Magical Raidwide / Lethal) - Collective Unconscious (party mitigation & regen) [intermission]")
            .UseCommand("mit.party.collective_unconscious")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3_9942_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 群龙·十亿核爆（群龙八重奏前致命AOE交命运之轮）", "P3 Gigaflare (Magical Raidwide / Lethal) - Collective Unconscious (party mitigation & regen) [2 hits]")
            .UseCommand("mit.party.collective_unconscious")
            .RetryUntilWindowEnd()
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_9941_4", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P3 夷为平地（群龙后致命死刑交擢升）", "P3 Flatten (Physical Tankbuster / Lethal) - Exaltation (single-target mitigation)")
            .UseCommand("mit.ally.exaltation")
            .RetryUntilWindowEnd()
            .Confirm("exaltation", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_9940_6", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 核爆吐息（收尾死刑交天星交错）", "P3 Flare Breath (Magical Tankbuster / Medium) - Celestial Intersection (single-target shield) [finale]")
            .UseCommand("mit.ally.celestial_intersection")
            .RetryUntilWindowEnd()
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);
    }
}
