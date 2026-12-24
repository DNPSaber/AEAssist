using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Tea.Astrologian;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.OnMechanic("p3_18539_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 时停·阿尔法之剑（上天结算连击交命运之轮）", "P3 Alpha Sword (Physical Multi-Hit / High) - Collective Unconscious (party mitigation & regen) [3 hits]")
            .UseCommand("mit.party.collective_unconscious")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3_19072_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 神罚射线（第一段死刑交天星交错）", "P3 Chastening Heat (Magical Tankbuster / Lethal) - Celestial Intersection (single-target shield) [tank swap]")
            .UseCommand("mit.ally.celestial_intersection")
            .RetryUntilWindowEnd()
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_19074_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 圣炎（第二段分摊死刑交天星交错第二层）", "P3 Divine Spear (Magical Tankbuster / Lethal) - Celestial Intersection (single-target shield) [tank swap, 3 hits]")
            .UseCommand("mit.ally.celestial_intersection")
            .RetryUntilWindowEnd()
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);
    }
}
