using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M10S.Scholar;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 55497, 70497);

        plan.OnMechanic("p3", "p3_46540_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 1500)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P3 惊涛骇浪（Magical/Knockback/Medium）· 沉稳咏唱防击退", "[H1] P3 Sick Swell (Magical Knockback / Medium) - Surecast (knockback immunity)")
            .UseCommand("util.anti_kb");

        plan.OnMechanic("p3", "p3_46540_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 1500)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P3 惊涛骇浪（Magical/Knockback/Medium）· 沉稳咏唱防击退", "[H2] P3 Sick Swell (Magical Knockback / Medium) - Surecast (knockback immunity)")
            .UseCommand("util.anti_kb");

        plan.OnMechanic("p3", "p3_46577_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P3 火浪急转（Magical/MultiHit/Medium）· 疾风怒涛10%减伤+移速", "[H2] P3 Blasting Snap (Magical MultiHit / Medium) - Expedient (party mitigation & sprint)")
            .UseCommand("mit.party.expedient")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3", "p3_46581_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P3 炽红返场（Magical/Raidwide/Medium）· 野战治疗阵10%减伤", "[H2] P3 Re-entry Blast (Magical Raidwide / Medium) - Sacred Soil (party 10% mitigation & regen)")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3", "p3_46521_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P3 斗志昂扬（Magical/Raidwide/High）· 召唤炽天双群盾", "[H2] P3 Divers' Dare (Magical Raidwide / High) - Summon Seraph (party Consolation shields)")
            .UseCommand("mit.party.seraph")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3", "p3_46529_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P3 空中旋火（Magical/MultiHit/Medium）· 野战治疗阵10%减伤", "[H2] P3 Alley-oop Inferno (Magical MultiHit / Medium) - Sacred Soil (party 10% mitigation & regen)")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3", "p3_46538_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P3 火浪回切（Magical/Raidwide/High）· 异想的幻光魔法减伤", "[H2] P3 Cutback Blaze (Magical Raidwide / High) - Fey Illumination (party magic mitigation)")
            .UseCommand("mit.party.fey_illumination")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3", "p3_46538_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P3 火浪回切（Magical/Raidwide/High）· 野战治疗阵10%减伤", "[H2] P3 Cutback Blaze (Magical Raidwide / High) - Sacred Soil (party 10% mitigation & regen)")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3", "p3_46521_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P3 斗志昂扬（Magical/Raidwide/High）· 野战治疗阵10%减伤", "[H1] P3 Divers' Dare (Magical Raidwide / High) - Sacred Soil (party 10% mitigation & regen)")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3", "p3_45953_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P3 火蛇夺浪（Magical/Raidwide/High）· 异想的幻光覆盖双蛇", "[H1] P3 Firesnaking (Magical Raidwide / High) - Fey Illumination (party magic mitigation)")
            .UseCommand("mit.party.fey_illumination")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3", "p3_46538_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P3 火浪回切（Magical/Raidwide/High）· 野战治疗阵10%减伤", "[H1] P3 Cutback Blaze (Magical Raidwide / High) - Sacred Soil (party 10% mitigation & regen)")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3", "p3_46585_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P3 立式火浪（Magical/TankBuster/High）· 生命回生法给MT", "[H1] P3 Vertical Blast (Magical TankBuster / High) - Protraction [target=mt]")
            .UseCommand("mit.ally.protraction", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3", "p3_46585_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P3 立式火浪（Magical/TankBuster/High）· 生命回生法给MT", "[H2] P3 Vertical Blast (Magical TankBuster / High) - Protraction [target=mt]")
            .UseCommand("mit.ally.protraction", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3", "p3_46586_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P3 立式水浪（Magical/TankBuster/Lethal）· 深谋远虑之策给ST（有豆子时）", "[H1] P3 Vertical Plunge (Magical TankBuster / Lethal) - Excogitation if Aetherflow [target=st]")
            .Run(TryExcogitationSt);

        plan.OnMechanic("p3", "p3_46586_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P3 立式水浪（Magical/TankBuster/Lethal）· 深谋远虑之策给ST（有豆子时）", "[H2] P3 Vertical Plunge (Magical TankBuster / Lethal) - Excogitation if Aetherflow [target=st]")
            .Run(TryExcogitationSt);

        plan.OnMechanic("p3", "p3_47390_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P3 腾火踏浪（Magical/TankBuster/High）· 生命回生法给MT", "[H1] P3 Hot Aerial (Magical TankBuster / High) - Protraction [target=mt]")
            .UseCommand("mit.ally.protraction", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3", "p3_47390_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P3 腾火踏浪（Magical/TankBuster/High）· 生命回生法给MT", "[H2] P3 Hot Aerial (Magical TankBuster / High) - Protraction [target=mt]")
            .UseCommand("mit.ally.protraction", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3", "p3_44486_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P3 深海冲击（Physical/TankBuster/Lethal）· 深谋远虑之策给ST（有豆子时）", "[H1] P3 Deep Impact (Physical TankBuster / Lethal) - Excogitation if Aetherflow [target=st]")
            .Run(TryExcogitationSt);

        plan.OnMechanic("p3", "p3_44486_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P3 深海冲击（Physical/TankBuster/Lethal）· 深谋远虑之策给ST（有豆子时）", "[H2] P3 Deep Impact (Physical TankBuster / Lethal) - Excogitation if Aetherflow [target=st]")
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
