using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M10S.Astrologian;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 54997, 74997);

        plan.OnMechanic("p3_46585_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("双体火死刑「立式火浪」(Magical/High)：天星交错覆盖单T减伤盾", "P3 Vertical Blast (Magical Tankbuster / High) - Celestial Intersection (single-target shield)")
            .UseCommand("mit.ally.celestial_intersection")
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46586_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("双体致死死刑「立式水浪」(Magical/Lethal)：擢升覆盖高额水死刑", "P3 Vertical Plunge (Magical Tankbuster / Lethal) - Exaltation (single-target mitigation)")
            .UseCommand("mit.ally.exaltation")
            .Confirm("exaltation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46521_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("双体全屏AOE「斗志昂扬」(Magical/High)：命运之轮覆盖群体减伤", "P3 Divers' Dare (Magical Raidwide / High) - Collective Unconscious (party mitigation & regen)")
            .UseCommand("mit.party.collective_unconscious")
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_48640_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3爆发期平砍「攻击」(Physical/Low)：天星交错稳住坦克血线", "P3 Attack (Physical Tankbuster / Low) - Celestial Intersection (single-target shield) [2 hits]")
            .UseCommand("mit.ally.celestial_intersection")
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_47390_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("连续死刑首段「腾火踏浪」(Magical/High)：天星交错护盾承伤", "P3 Hot Aerial (Magical Tankbuster / High) - Celestial Intersection (single-target shield)")
            .UseCommand("mit.ally.celestial_intersection")
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_48639_8", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("双体阶段击退「攻击」(Knockback/Medium)：开启沉稳咏唱防击退", "P3 Attack (Physical Knockback / Medium) - Surecast (knockback immunity) [2 hits]")
            .UseCommand("util.anti_kb");
        plan.OnMechanic("p3_46538_1", TimelineAnchor.Impact, leadMs: 5000, windowMs: 2000)
            .Note("双体全屏AOE「火浪回切」(Magical/High)：中间学派铺设长效群盾", "P3 Cutback Blaze (Magical Raidwide / High) - Neutral Sect (party shield & healing boost)")
            .UseCommand("mit.party.neutral_sect")
            .Confirm("neutral-sect", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_44486_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("致死级死刑「深海冲击」(Physical/Lethal)：擢升覆盖高额物理死刑", "P3 Deep Impact (Physical Tankbuster / Lethal) - Exaltation (single-target mitigation)")
            .UseCommand("mit.ally.exaltation")
            .Confirm("exaltation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46564_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3末段死刑「腾水踏浪」(Magical/Medium)：天星交错护盾过渡转场", "P3 Deep Aerial (Magical Tankbuster / Medium) - Celestial Intersection (single-target shield) [intermission]")
            .UseCommand("mit.ally.celestial_intersection")
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);
    }
}
