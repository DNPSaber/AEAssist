using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Astrologian;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.HoldBurstWindow("p3", 31699, 44024);
        plan.AllowBurstWindow("p3", 44024, 64024);

        plan.OnMechanic("p3_11517_1", TimelineAnchor.Impact, leadMs: 2994, windowMs: 2000)
            .Note("P3 大地粉碎（土神落地AOE交中间学派）", "P3 Geocrush (Magical Raidwide / Medium) - Neutral Sect (party shield & healing boost) [post-retarget, 2 hits]")
            .UseCommand("mit.party.neutral_sect")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3_11152_1", TimelineAnchor.Impact, leadMs: 4000, windowMs: 2000)
            .Note("P3 大地之怒（土神转场致命AOE交大宇宙）", "P3 Earthen Fury (Magical Raidwide / Lethal) - Macrocosmos (party damage-revert heal) [intermission]")
            .UseCommand("mit.party.macrocosmos")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3_11106_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 碎岩（第一轮死刑交天星交错）", "P3 Rock Buster (Physical Tankbuster / Medium) - Celestial Intersection (single-target shield)")
            .UseCommand("mit.ally.celestial_intersection")
            .RetryUntilWindowEnd()
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_11107_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P3 山崩（第一轮死刑连击交擢升）", "P3 Mountain Buster (Physical Tankbuster / Lethal) - Exaltation (single-target mitigation)")
            .UseCommand("mit.ally.exaltation")
            .RetryUntilWindowEnd()
            .Confirm("exaltation", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_11111_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 大怒震（石牢后全屏AOE交命运之轮）", "P3 Upheaval (Magical Raidwide / Medium) - Collective Unconscious (party mitigation & regen)")
            .UseCommand("mit.party.collective_unconscious")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3_11107_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P3 山崩（慢打分支第二轮死刑交擢升）", "P3 Mountain Buster (Physical Tankbuster / Lethal) - Exaltation (single-target mitigation)")
            .UseCommand("mit.ally.exaltation")
            .RetryUntilWindowEnd()
            .Confirm("exaltation", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_11106_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 碎岩（慢打分支第三轮死刑交天星交错）", "P3 Rock Buster (Physical Tankbuster / High) - Celestial Intersection (single-target shield)")
            .UseCommand("mit.ally.celestial_intersection")
            .RetryUntilWindowEnd()
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);
    }
}
