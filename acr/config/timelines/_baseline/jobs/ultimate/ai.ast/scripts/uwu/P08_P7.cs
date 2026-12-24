using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Astrologian;

public sealed class P08_P7Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p7");

        plan.HoldBurstWindow("p7", 32840, 73112);
        plan.AllowBurstWindow("p7", 73112, 86330);

        plan.OnMechanic("p7_11081_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 三运·中高压（上天连线死刑交天星交错）", "P7 Mesohigh (Magical Tankbuster / Low) - Celestial Intersection (single-target shield)")
            .UseCommand("mit.ally.celestial_intersection")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p7_11075_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P7 三运·羽枪（上天点名死刑交擢升）", "P7 Featherlance (Magical Tankbuster / High) - Exaltation (single-target mitigation)")
            .UseCommand("mit.ally.exaltation")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p7_11147_1", TimelineAnchor.Impact, leadMs: 5000, windowMs: 2000)
            .Note("P7 三运·究极（落地致命AOE交中间学派）", "P7 Ultima (Magical Raidwide / Lethal) - Neutral Sect (party shield & healing boost) [post-retarget]")
            .UseCommand("mit.party.neutral_sect")
            .RetryUntilWindowEnd()
            .Confirm("neutral-sect", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_11144_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P7 以太波动（击退前开沉稳咏唱）", "P7 Aetheric Boom (Magical Knockback / Medium) - Surecast (knockback immunity)")
            .UseCommand("util.anti_kb")
            .Confirm("surecast", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_11145_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 以太炸弹（连续分摊撞球交命运之轮）", "P7 Aetheroplasm (Magical Multi-Hit / Lethal) - Collective Unconscious (party mitigation & regen) [4 hits]")
            .UseCommand("mit.party.collective_unconscious")
            .RetryUntilWindowEnd()
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);
    }
}
