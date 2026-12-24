using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M10S.Astrologian;

public sealed class P04_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 21897, 41897);
        plan.AllowBurstWindow("p4", 141897, 161897);

        plan.OnMechanic("p4_44487_1", TimelineAnchor.Impact, leadMs: 0, windowMs: 2000)
            .Note("P4入场连续AOE「混合爆破」(Magical/Medium)：命运之轮群减与缓回", "P4 Scathing Steam (Magical Raidwide / Medium) - Collective Unconscious (party mitigation & regen)")
            .UseCommand("mit.party.collective_unconscious")
            .RetryUntilWindowEnd()
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_46546_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("极限浪波期间单点「极限浪波」(Magical/Low)：天星交错护盾稳血", "P4 Xtreme Wave (Magical Tankbuster / Low) - Celestial Intersection (single-target shield)")
            .UseCommand("mit.ally.celestial_intersection")
            .RetryUntilWindowEnd()
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_46546_5", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("极限浪波中段「极限浪波」(Magical/Medium)：擢升减伤回血", "P4 Xtreme Wave (Magical Tankbuster / Medium) - Exaltation (single-target mitigation)")
            .UseCommand("mit.ally.exaltation")
            .RetryUntilWindowEnd()
            .Confirm("exaltation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_46510_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("致死级全屏大招「极限火蛇夺浪」(Magical/Lethal)：命运之轮覆盖减伤", "P4 Xtreme Firesnaking (Magical Raidwide / Lethal) - Collective Unconscious (party mitigation & regen)")
            .UseCommand("mit.party.collective_unconscious")
            .RetryUntilWindowEnd()
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_46511_1", TimelineAnchor.Impact, leadMs: 5000, windowMs: 2000)
            .Note("同步高伤全屏「极限水蛇夺浪」(Magical/High)：叠加中间学派强效群盾", "P4 Xtreme Watersnaking (Magical Raidwide / High) - Neutral Sect (party shield & healing boost)")
            .UseCommand("mit.party.neutral_sect")
            .RetryUntilWindowEnd()
            .Confirm("neutral-sect", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_46585_1", TimelineAnchor.Impact, leadMs: 4000, windowMs: 2000)
            .Note("终盘双死刑「立式火浪」(Magical/High)：天星交错护盾承伤", "P4 Vertical Blast (Magical Tankbuster / High) - Celestial Intersection (single-target shield) [finale]")
            .UseCommand("mit.ally.celestial_intersection")
            .RetryUntilWindowEnd()
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_46586_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("终盘致死死刑「立式水浪」(Magical/Lethal)：擢升覆盖高额水死刑", "P4 Vertical Plunge (Magical Tankbuster / Lethal) - Exaltation (single-target mitigation) [finale]")
            .UseCommand("mit.ally.exaltation")
            .RetryUntilWindowEnd()
            .Confirm("exaltation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_46577_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("终盘收尾死刑「火浪急转」(Magical/Medium)：天星交错护盾收尾", "P4 Blasting Snap (Magical Tankbuster / Medium) - Celestial Intersection (single-target shield) [finale, 4 hits]")
            .UseCommand("mit.ally.celestial_intersection")
            .RetryUntilWindowEnd()
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_46540_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 1500)
            .Note("P4 惊涛骇浪（全团击退）· 沉稳咏唱防击退", "P4 Sick Swell (Magical Knockback / Medium) - Surecast (knockback immunity)")
            .UseCommand("util.anti_kb");
    }
}
