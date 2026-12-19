using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M9S.Astrologian;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 60366, 80366);

        plan.OnMechanic("p2_47048_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P2棺材匠段平砍「攻击」(Magical/Low)：对当前T施放擢升缓回与减伤", "P2 Attack (Magical Tankbuster / Low) - Exaltation (single-target mitigation) [3 hits]")
            .UseCommand("mit.ally.exaltation")
            .Confirm("exaltation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_45926_1", TimelineAnchor.Impact, leadMs: 5000, windowMs: 2000)
            .Note("P2爆发期全屏AOE「施虐的尖啸」(Magical/High)：中间学派覆盖全队盾减", "P2 Sadistic Screech (Magical Raidwide / High) - Neutral Sect (party shield & healing boost)")
            .UseCommand("mit.party.neutral_sect")
            .Confirm("neutral-sect", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_47048_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2末段平砍「攻击」(Magical/Low)：补天星交错护盾过渡转场", "P2 Attack (Magical Tankbuster / Low) - Celestial Intersection (single-target shield) [intermission]")
            .UseCommand("mit.ally.celestial_intersection")
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);
    }
}
