using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Fru.Astrologian;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3", "p3-end");

        plan.AllowBurstWindow("p3", 53172, 73172);

        plan.OnMechanic("p3_40266_1", TimelineAnchor.Impact, leadMs: 5000, windowMs: 2000)
            .Note("P3 时间压缩·绝（全屏致命AOE交中间学派）", "P3 Ultimate Relativity (Magical Raidwide / Lethal) - Neutral Sect (party shield & healing boost)")
            .UseCommand("mit.party.neutral_sect")
            .Confirm("neutral-sect", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_40276_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P3 一运·黑暗爆炎（时间压缩期间高伤死刑交擢升）", "P3 Dark Fire III (Magical Tankbuster / Lethal) - Exaltation (single-target mitigation) [2 hits]")
            .UseCommand("mit.ally.exaltation")
            .Confirm("exaltation", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_40277_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 一运·黑暗神圣（三段分摊致命AOE交命运之轮）", "P3 Unholy Darkness (Magical Raidwide / Lethal) - Collective Unconscious (party mitigation & regen)")
            .UseCommand("mit.party.collective_unconscious")
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_40290_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 黑色光环（一运后致命死刑交天星交错）", "P3 Black Halo (Physical Tankbuster / Lethal) - Celestial Intersection (single-target shield)")
            .UseCommand("mit.ally.celestial_intersection")
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_40182_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P3 暗夜舞蹈（二运引导死刑交擢升）", "P3 Darkest Dance (Physical Tankbuster / Lethal) - Exaltation (single-target mitigation)")
            .UseCommand("mit.ally.exaltation")
            .Confirm("exaltation", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_40264_7", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 脉冲星震波前平A死刑（交天星交错）", "P3 Attack (Magical Tankbuster / Medium) - Celestial Intersection (single-target shield)")
            .UseCommand("mit.ally.celestial_intersection")
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_40335_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 记忆终结（转P4前致命AOE交命运之轮）", "P3 Memory's End (Magical Raidwide / Lethal) - Collective Unconscious (party mitigation & regen)")
            .UseCommand("mit.party.collective_unconscious");
    }
}
