using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.Astrologian;

public sealed class P03_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 0, 8855);
        plan.AllowBurstWindow("p2", 108855, 128855);

        plan.OnMechanic("p2_9909_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P2 巴哈姆特之爪（第一轮死刑连击交擢升）", "P2 Bahamut's Claw (Physical Tankbuster / High) - Exaltation (single-target mitigation) [tank swap, 5 hits]")
            .UseCommand("mit.ally.exaltation")
            .RetryUntilWindowEnd()
            .Confirm("exaltation", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_9927_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 雷光链（点名连带伤害交天星交错）", "P2 Chain Lightning (Magical Tankbuster / Low) - Celestial Intersection (single-target shield)")
            .UseCommand("mit.ally.celestial_intersection")
            .RetryUntilWindowEnd()
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_9917_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 热离子光束（分摊全屏AOE交命运之轮）", "P2 Thermionic Beam (Magical Raidwide / High) - Collective Unconscious (party mitigation & regen)")
            .UseCommand("mit.party.collective_unconscious")
            .RetryUntilWindowEnd()
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_9909_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 巴哈姆特之爪（第二轮死刑连击交天星交错）", "P2 Bahamut's Claw (Physical Tankbuster / Low) - Celestial Intersection (single-target shield) [5 hits]")
            .UseCommand("mit.ally.celestial_intersection")
            .RetryUntilWindowEnd()
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_9910_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 凶鸟尖喙（死刑点名交天星交错）", "P2 Ravensbeak (Physical Tankbuster / High) - Celestial Intersection (single-target shield) [tank swap]")
            .UseCommand("mit.ally.celestial_intersection")
            .RetryUntilWindowEnd()
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);
    }
}
