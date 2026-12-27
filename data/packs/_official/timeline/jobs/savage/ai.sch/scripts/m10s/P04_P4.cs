using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M10S.Scholar;

public sealed class P04_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 22397, 37397);
        plan.AllowBurstWindow("p4", 142397, 157397);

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
            .Note("[H2] P4 混合爆破（Magical/Raidwide/Medium）· 野战治疗阵10%减伤", "[H2] P4 Scathing Steam (Magical Raidwide / Medium) - Sacred Soil (party 10% mitigation & regen)")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4", "p4_44487_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P4 混合爆破（Magical/Raidwide/Medium）· 炽天附体覆盖连环爆破", "[H2] P4 Scathing Steam (Magical Raidwide / Medium) - Seraphism (party instant shields & HoT)")
            .UseCommand("mit.party.seraphism")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4", "p4_46529_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P4 空中旋火（Magical/MultiHit/Medium）· 野战治疗阵10%减伤", "[H2] P4 Alley-oop Inferno (Magical MultiHit / Medium) - Sacred Soil (party 10% mitigation & regen)")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4", "p4_46521_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P4 斗志昂扬（Magical/Raidwide/Medium）· 疾风怒涛10%减伤+移速", "[H2] P4 Divers' Dare (Magical Raidwide / Medium) - Expedient (party mitigation & sprint)")
            .UseCommand("mit.party.expedient")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4", "p4_46510_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P4 极限火蛇夺浪（Magical/Raidwide/Lethal）· 召唤炽天双群盾", "[H2] P4 Xtreme Firesnaking (Magical Raidwide / Lethal) - Summon Seraph (party Consolation shields)")
            .UseCommand("mit.party.seraph")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4", "p4_46510_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P4 极限火蛇夺浪（Magical/Raidwide/Lethal）· 野战治疗阵10%减伤", "[H2] P4 Xtreme Firesnaking (Magical Raidwide / Lethal) - Sacred Soil (party 10% mitigation & regen)")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4", "p4_46581_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P4 炽红返场（Magical/Raidwide/Medium）· 野战治疗阵收尾 [finale]", "[H2] P4 Re-entry Blast (Magical Raidwide / Medium) - Sacred Soil (party 10% mitigation & regen) [finale]")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4", "p4_44487_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P4 混合爆破（Magical/Raidwide/Medium）· 野战治疗阵10%减伤", "[H1] P4 Scathing Steam (Magical Raidwide / Medium) - Sacred Soil (party 10% mitigation & regen)")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4", "p4_46510_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P4 极限火蛇夺浪（Magical/Raidwide/Lethal）· 野战治疗阵10%减伤", "[H1] P4 Xtreme Firesnaking (Magical Raidwide / Lethal) - Sacred Soil (party 10% mitigation & regen)")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4", "p4_46510_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P4 极限火蛇夺浪（Magical/Raidwide/Lethal）· 召唤炽天双群盾", "[H1] P4 Xtreme Firesnaking (Magical Raidwide / Lethal) - Summon Seraph (party Consolation shields)")
            .UseCommand("mit.party.seraph")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4", "p4_46546_5", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P4 极限浪波（Magical/TankBuster/Medium）· 深谋远虑之策给ST（有豆子时）", "[H1] P4 Xtreme Wave (Magical TankBuster / Medium) - Excogitation if Aetherflow [target=st]")
            .Run(TryExcogitationSt);

        plan.OnMechanic("p4", "p4_46546_5", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P4 极限浪波（Magical/TankBuster/Medium）· 深谋远虑之策给ST（有豆子时）", "[H2] P4 Xtreme Wave (Magical TankBuster / Medium) - Excogitation if Aetherflow [target=st]")
            .Run(TryExcogitationSt);

        plan.OnMechanic("p4", "p4_46585_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P4 立式火浪（Magical/TankBuster/High）· 生命回生法给MT [finale]", "[H1] P4 Vertical Blast (Magical TankBuster / High) - Protraction [target=mt] [finale]")
            .UseCommand("mit.ally.protraction", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4", "p4_46585_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P4 立式火浪（Magical/TankBuster/High）· 生命回生法给MT [finale]", "[H2] P4 Vertical Blast (Magical TankBuster / High) - Protraction [target=mt] [finale]")
            .UseCommand("mit.ally.protraction", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4", "p4_46586_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P4 立式水浪（Magical/TankBuster/Lethal）· 深谋远虑之策给ST（有豆子时） [finale]", "[H1] P4 Vertical Plunge (Magical TankBuster / Lethal) - Excogitation if Aetherflow [target=st] [finale]")
            .Run(TryExcogitationSt);

        plan.OnMechanic("p4", "p4_46586_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P4 立式水浪（Magical/TankBuster/Lethal）· 深谋远虑之策给ST（有豆子时） [finale]", "[H2] P4 Vertical Plunge (Magical TankBuster / Lethal) - Excogitation if Aetherflow [target=st] [finale]")
            .Run(TryExcogitationSt);
    }

    private static void TryExcogitationSt(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.JobGauge?.Scholar is { Aetherflow: > 0 })
        {
            ctx.InvokeCommand("mit.ally.excogitation", "target", TimelineValue.FromUtf8String("st"));
        }
    }
}
