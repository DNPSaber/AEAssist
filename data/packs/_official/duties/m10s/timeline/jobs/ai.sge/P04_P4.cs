using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M10S.Sage;

public sealed class P04_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 22397, 42397);
        plan.AllowBurstWindow("p4", 142397, 162397);

        plan.OnMechanic("p4", "p4_46540_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 1500)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P4 惊涛骇浪（Magical/Knockback/Medium）· 沉稳咏唱防击退", "[H1] P4 Sick Swell (Magical Knockback / Medium) - Surecast (knockback immunity)")
            .UseCommand("util.anti_kb");

        plan.OnMechanic("p4", "p4_46540_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 1500)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P4 惊涛骇浪（Magical/Knockback/Medium）· 沉稳咏唱防击退", "[H2] P4 Sick Swell (Magical Knockback / Medium) - Surecast (knockback immunity)")
            .UseCommand("util.anti_kb");

        plan.OnMechanic("p4", "p4_44487_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P4 混合爆破（Magical/Raidwide/Medium）· 坚角清汁10%减伤", "[H2] P4 Scathing Steam (Magical Raidwide / Medium) - Kerachole (party 10% mitigation & regen)")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4", "p4_44487_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P4 混合爆破（Magical/Raidwide/Medium）· 整体论群盾+10%减伤", "[H2] P4 Scathing Steam (Magical Raidwide / Medium) - Holos (party heal, shield & 10% mitigation)")
            .UseCommand("mit.party.holos")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4", "p4_46520_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P4 斗志昂扬（Magical/Raidwide/Medium）· 泛海马全团多层盾", "[H2] P4 Divers' Dare (Magical Raidwide / Medium) - Panhaima (party multi-stack shield)")
            .UseCommand("mit.party.panhaima")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4", "p4_46529_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P4 空中旋火（Magical/MultiHit/Medium）· 坚角清汁覆盖8段火旋", "[H2] P4 Alley-oop Inferno (Magical MultiHit / Medium) - Kerachole (party 10% mitigation & regen)")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4", "p4_46510_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P4 极限火蛇夺浪（Magical/Raidwide/Lethal）· 坚角清汁10%减伤", "[H2] P4 Xtreme Firesnaking (Magical Raidwide / Lethal) - Kerachole (party 10% mitigation & regen)")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4", "p4_46510_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P4 极限火蛇夺浪（Magical/Raidwide/Lethal）· 哲学增疗应对极限双蛇", "[H2] P4 Xtreme Firesnaking (Magical Raidwide / Lethal) - Philosophia (party healing boost & HoT)")
            .UseCommand("mit.party.philosophia")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4", "p4_46581_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P4 炽红返场（Magical/Raidwide/Medium）· 坚角清汁收尾 [finale]", "[H2] P4 Re-entry Blast (Magical Raidwide / Medium) - Kerachole (party 10% mitigation & regen) [finale]")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4", "p4_44487_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P4 混合爆破（Magical/Raidwide/Medium）· 坚角清汁10%减伤", "[H1] P4 Scathing Steam (Magical Raidwide / Medium) - Kerachole (party 10% mitigation & regen)")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4", "p4_46510_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P4 极限火蛇夺浪（Magical/Raidwide/Lethal）· 坚角清汁10%减伤", "[H1] P4 Xtreme Firesnaking (Magical Raidwide / Lethal) - Kerachole (party 10% mitigation & regen)")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4", "p4_46510_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P4 极限火蛇夺浪（Magical/Raidwide/Lethal）· 整体论群盾+10%减伤", "[H1] P4 Xtreme Firesnaking (Magical Raidwide / Lethal) - Holos (party heal, shield & 10% mitigation)")
            .UseCommand("mit.party.holos")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4", "p4_46546_5", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P4 极限浪波（Magical/TankBuster/Medium）· 白牛清汁10%减伤给ST", "[H1] P4 Xtreme Wave (Magical TankBuster / Medium) - Taurochole [target=st]")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4", "p4_46546_5", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P4 极限浪波（Magical/TankBuster/Medium）· 白牛清汁10%减伤给ST", "[H2] P4 Xtreme Wave (Magical TankBuster / Medium) - Taurochole [target=st]")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4", "p4_46585_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P4 立式火浪（Magical/TankBuster/High）· 海马多层盾给MT [finale]", "[H1] P4 Vertical Blast (Magical TankBuster / High) - Haima [target=mt] [finale]")
            .UseCommand("mit.ally.haima", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4", "p4_46585_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P4 立式火浪（Magical/TankBuster/High）· 海马多层盾给MT [finale]", "[H2] P4 Vertical Blast (Magical TankBuster / High) - Haima [target=mt] [finale]")
            .UseCommand("mit.ally.haima", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4", "p4_46586_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P4 立式水浪（Magical/TankBuster/Lethal）· 白牛清汁10%减伤给ST [finale]", "[H1] P4 Vertical Plunge (Magical TankBuster / Lethal) - Taurochole [target=st] [finale]")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4", "p4_46586_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P4 立式水浪（Magical/TankBuster/Lethal）· 白牛清汁10%减伤给ST [finale]", "[H2] P4 Vertical Plunge (Magical TankBuster / Lethal) - Taurochole [target=st] [finale]")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();
    }
}
