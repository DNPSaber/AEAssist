using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M10S.Astrologian;

public sealed class P04_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 21897, 41897);
        plan.AllowBurstWindow("p4", 141897, 161897);

        plan.OnMechanic("p4", "p4_46540_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 1500)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P4 惊涛骇浪（Magical/Knockback/Medium）· 沉稳咏唱防击退", "[H1] P4 Sick Swell (Magical Knockback / Medium) - Surecast (knockback immunity)")
            .UseCommand("util.anti_kb");

        plan.OnMechanic("p4", "p4_46540_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 1500)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P4 惊涛骇浪（Magical/Knockback/Medium）· 沉稳咏唱防击退", "[H2] P4 Sick Swell (Magical Knockback / Medium) - Surecast (knockback immunity)")
            .UseCommand("util.anti_kb");

        plan.OnMechanic("p4", "p4_44487_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P4 混合爆破（Magical/Raidwide/Medium）· 命运之轮群减缓回", "[H1] P4 Scathing Steam (Magical Raidwide / Medium) - Collective Unconscious (party mitigation & regen)")
            .UseCommand("mit.party.collective_unconscious")
            .RetryUntilWindowEnd()
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4", "p4_46529_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P4 空中旋火（Magical/MultiHit/Medium）· 大宇宙覆盖8段火旋（就绪时）", "[H1] P4 Alley-oop Inferno (Magical MultiHit / Medium) - Macrocosmos (if ready)")
            .Run(TryCastMacrocosmos);

        plan.OnMechanic("p4", "p4_46521_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P4 斗志昂扬（Magical/Raidwide/Medium）· 命运之轮群减缓回", "[H1] P4 Divers' Dare (Magical Raidwide / Medium) - Collective Unconscious (party mitigation & regen)")
            .UseCommand("mit.party.collective_unconscious")
            .RetryUntilWindowEnd()
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4", "p4_46510_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P4 极限火蛇夺浪（Magical/Raidwide/Lethal）· 中间学派长效群盾", "[H1] P4 Xtreme Firesnaking (Magical Raidwide / Lethal) - Neutral Sect (party shield & heal boost)")
            .UseCommand("mit.party.neutral_sect")
            .RetryUntilWindowEnd()
            .Confirm("neutral-sect", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4", "p4_44487_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P4 混合爆破（Magical/Raidwide/Medium）· 命运之轮群减缓回", "[H2] P4 Scathing Steam (Magical Raidwide / Medium) - Collective Unconscious (party mitigation & regen)")
            .UseCommand("mit.party.collective_unconscious")
            .RetryUntilWindowEnd()
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4", "p4_46510_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P4 极限火蛇夺浪（Magical/Raidwide/Lethal）· 中间学派长效群盾", "[H2] P4 Xtreme Firesnaking (Magical Raidwide / Lethal) - Neutral Sect (party shield & heal boost)")
            .UseCommand("mit.party.neutral_sect")
            .RetryUntilWindowEnd()
            .Confirm("neutral-sect", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4", "p4_46546_5", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P4 极限浪波（Magical/TankBuster/Medium）· 天星交错给MT", "[H1] P4 Xtreme Wave (Magical TankBuster / Medium) - Celestial Intersection [target=mt]")
            .UseCommand("mit.ally.celestial_intersection", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd()
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4", "p4_46546_5", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P4 极限浪波（Magical/TankBuster/Medium）· 天星交错给MT", "[H2] P4 Xtreme Wave (Magical TankBuster / Medium) - Celestial Intersection [target=mt]")
            .UseCommand("mit.ally.celestial_intersection", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd()
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4", "p4_46585_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P4 立式火浪（Magical/TankBuster/High）· 天星交错给MT [finale]", "[H1] P4 Vertical Blast (Magical TankBuster / High) - Celestial Intersection [target=mt] [finale]")
            .UseCommand("mit.ally.celestial_intersection", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd()
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4", "p4_46585_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P4 立式火浪（Magical/TankBuster/High）· 天星交错给MT [finale]", "[H2] P4 Vertical Blast (Magical TankBuster / High) - Celestial Intersection [target=mt] [finale]")
            .UseCommand("mit.ally.celestial_intersection", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd()
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4", "p4_46586_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P4 立式水浪（Magical/TankBuster/Lethal）· 擢升10%减伤给ST [finale]", "[H1] P4 Vertical Plunge (Magical TankBuster / Lethal) - Exaltation [target=st] [finale]")
            .UseCommand("mit.ally.exaltation", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd()
            .Confirm("exaltation", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4", "p4_46586_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P4 立式水浪（Magical/TankBuster/Lethal）· 擢升10%减伤给ST [finale]", "[H2] P4 Vertical Plunge (Magical TankBuster / Lethal) - Exaltation [target=st] [finale]")
            .UseCommand("mit.ally.exaltation", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd()
            .Confirm("exaltation", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4", "p4_46577_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P4 火浪急转（Magical/TankBuster/Medium）· 天星交错收尾 [finale]", "[H1] P4 Blasting Snap (Magical TankBuster / Medium) - Celestial Intersection [target=mt] [finale]")
            .UseCommand("mit.ally.celestial_intersection", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd()
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4", "p4_46577_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P4 火浪急转（Magical/TankBuster/Medium）· 天星交错收尾 [finale]", "[H2] P4 Blasting Snap (Magical TankBuster / Medium) - Celestial Intersection [target=mt] [finale]")
            .UseCommand("mit.ally.celestial_intersection", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd()
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);
    }

    private static void TryCastMacrocosmos(in CombatFrame frame, ITimelineJobContext ctx)
    {
        ctx.InvokeCommand("mit.party.macrocosmos");
    }
}
