using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.Astrologian;

public sealed class P06_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 61942, 81942);
        plan.AllowBurstWindow("p4", 181942, 201942);

        plan.OnMechanic("p4_9906_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 1500)
            .Note("P4 群龙八重奏·旋风冲（防击退交沉稳咏唱，覆盖后续百万核爆击退）", "P4 Twisting Dive (Physical Knockback / Medium) - Surecast (knockback immunity)")
            .UseCommand("util.anti_kb");

        plan.OnMechanic("p4_9951_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 群龙八重奏·百万核爆（上天连续分摊伤害交命运之轮）", "P4 Megaflare (Magical Multi-Hit / Medium) - Collective Unconscious (party mitigation & regen) [4 hits]")
            .UseCommand("mit.party.collective_unconscious")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4_9896_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 双体·垂直下落（双T开场死刑交天星交错，爆发窗口内不设确认超时）", "P4 Plummet (Physical Tankbuster / Medium) - Celestial Intersection (single-target shield) [opener]")
            .UseCommand("mit.ally.celestial_intersection")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4_9917_1", TimelineAnchor.Impact, leadMs: 5000, windowMs: 2000)
            .Note("P4 双体·热离子光束（全屏分摊AOE交中间学派）", "P4 Thermionic Beam (Magical Raidwide / High) - Neutral Sect (party shield & healing boost)")
            .UseCommand("mit.party.neutral_sect")
            .RetryUntilWindowEnd()
            .Confirm("neutral-sect", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_9914_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 双体·百万核爆（致命AOE交命运之轮）", "P4 Megaflare (Magical Raidwide / Lethal) - Collective Unconscious (party mitigation & regen)")
            .UseCommand("mit.party.collective_unconscious")
            .RetryUntilWindowEnd()
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_9910_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 双体·凶鸟尖喙（死刑交天星交错）", "P4 Ravensbeak (Physical Tankbuster / Lethal) - Celestial Intersection (single-target shield) [tank swap]")
            .UseCommand("mit.ally.celestial_intersection")
            .RetryUntilWindowEnd()
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_9897_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P4 双体·死刑（双塔尼亚致命死刑交擢升）", "P4 Death Sentence (Physical Tankbuster / Lethal) - Exaltation (single-target mitigation) [tank swap]")
            .UseCommand("mit.ally.exaltation")
            .RetryUntilWindowEnd()
            .Confirm("exaltation", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_9918_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 双体·凶鸟冲（第二轮死刑交天星交错）", "P4 Raven Dive (Physical Tankbuster / Low) - Celestial Intersection (single-target shield)")
            .UseCommand("mit.ally.celestial_intersection")
            .RetryUntilWindowEnd()
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_9961_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 双体·万亿核爆（进黄金巴哈前致命AOE交命运之轮）", "P4 Teraflare (Magical Raidwide / Lethal) - Collective Unconscious (party mitigation & regen)")
            .UseCommand("mit.party.collective_unconscious")
            .RetryUntilWindowEnd()
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);
    }
}
