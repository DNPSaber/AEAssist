using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Astrologian;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2", "fire-end");

        plan.HoldBurstWindow("p2", 0, 13525);
        plan.AllowBurstWindow("p2", 13525, 33525);

        plan.OnMechanic("p2_11102_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 地狱之火炎（火神开场AOE交命运之轮）", "P2 Hellfire (Magical Raidwide / High) - Collective Unconscious (party mitigation & regen) [opener]")
            .UseCommand("mit.party.collective_unconscious")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_11095_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P2 火神爆裂（击退前开沉稳咏唱）", "P2 Vulcan Burst (Magical Knockback / Medium) - Surecast (knockback immunity)")
            .UseCommand("util.anti_kb")
            .Confirm("surecast", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_11094_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 烈焰焚烧（第一段顺劈死刑交天星交错）", "P2 Incinerate (Magical Tankbuster / High) - Celestial Intersection (single-target shield) [tank swap]")
            .UseCommand("mit.ally.celestial_intersection")
            .RetryUntilWindowEnd()
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_11094_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 烈焰焚烧（第二段顺劈死刑交天星交错第二层）", "P2 Incinerate (Magical Tankbuster / High) - Celestial Intersection (single-target shield) [tank swap]")
            .UseCommand("mit.ally.celestial_intersection")
            .RetryUntilWindowEnd()
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_11102_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 地狱之火炎（觉醒全屏大AOE交命运之轮）", "P2 Hellfire (Magical Raidwide / Lethal) - Collective Unconscious (party mitigation & regen)")
            .UseCommand("mit.party.collective_unconscious")
            .RetryUntilWindowEnd()
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_11099_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 灼热咆哮（火神后半程死刑交天星交错）", "P2 Inferno Howl (Magical Tankbuster / Low) - Celestial Intersection (single-target shield)")
            .UseCommand("mit.ally.celestial_intersection")
            .RetryUntilWindowEnd()
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);
    }
}
