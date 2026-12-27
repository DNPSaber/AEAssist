using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Tea.Scholar;

public sealed class P07_P6Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p6");

        plan.HoldBurstWindow("p6", 6670, 77913);
        plan.AllowBurstWindow("p6", 77913, 81785);
        plan.AllowBurstWindow("p6", 197913, 212913);
        plan.AllowBurstWindow("p6", 317913, 332913);

        plan.OnMechanic("p6_18573_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P6 群体断罪（Magical/MultiHit/Low）· 野战治疗阵", "[H2] P6 Collective Reprobation (Magical MultiHit / Low) - Sacred Soil")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p6_18530_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P6 连带神判（Magical/Raidwide/High）· 野战治疗阵", "[H1] P6 Plaint of Solidarity (Magical Raidwide / High) - Sacred Soil")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p6_18530_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P6 连带神判（Magical/Raidwide/High）· 野战治疗阵", "[H2] P6 Plaint of Solidarity (Magical Raidwide / High) - Sacred Soil")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p6_18579_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P6 加重诛罚（Magical/TankBuster/High）· 生命回生法(MT) · Lv86技能，Lv80同步不可用", "[H1] P6 Ordained Capital Punishment (Magical TankBuster / High) - Protraction [target=mt] - Lv86 skill, N/A synced Lv80")
            .UseCommand("mit.ally.protraction", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p6_18579_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P6 加重诛罚（Magical/TankBuster/High）· 生命回生法(ST) · Lv86技能，Lv80同步不可用", "[H2] P6 Ordained Capital Punishment (Magical TankBuster / High) - Protraction [target=st] - Lv86 skill, N/A synced Lv80")
            .UseCommand("mit.ally.protraction", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p6_18577_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P6 诛罚（Magical/TankBuster/Lethal）· 深谋远虑之策(MT) · 豆子就绪时深谋远虑(MT)", "[H1] P6 Ordained Punishment (Magical TankBuster / Lethal) - Excogitation [target=mt] - Excogitation if Aetherflow ready (MT)")
            .Run(TryExcogitationMt);

        plan.OnMechanic("p6_18577_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P6 诛罚（Magical/TankBuster/Lethal）· 深谋远虑之策(ST) · 豆子就绪时深谋远虑(ST)", "[H2] P6 Ordained Punishment (Magical TankBuster / Lethal) - Excogitation [target=st] - Excogitation if Aetherflow ready (ST)")
            .Run(TryExcogitationSt);

        plan.OnMechanic("p6_18530_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P6 连带神判（Magical/Raidwide/High）· 野战治疗阵", "[H1] P6 Plaint of Solidarity (Magical Raidwide / High) - Sacred Soil")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p6_18530_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P6 连带神判（Magical/Raidwide/High）· 野战治疗阵", "[H2] P6 Plaint of Solidarity (Magical Raidwide / High) - Sacred Soil")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p6_18579_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P6 加重诛罚（Magical/TankBuster/Lethal）· 生命回生法(MT) · Lv86技能，Lv80同步不可用", "[H1] P6 Ordained Capital Punishment (Magical TankBuster / Lethal) - Protraction [target=mt] - Lv86 skill, N/A synced Lv80")
            .UseCommand("mit.ally.protraction", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p6_18579_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P6 加重诛罚（Magical/TankBuster/Lethal）· 生命回生法(ST) · Lv86技能，Lv80同步不可用", "[H2] P6 Ordained Capital Punishment (Magical TankBuster / Lethal) - Protraction [target=st] - Lv86 skill, N/A synced Lv80")
            .UseCommand("mit.ally.protraction", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p6_18580_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P6 株连（Magical/Raidwide/Lethal）· 异想的幻光", "[H1] P6 Irresistible Grace (Magical Raidwide / Lethal) - Fey Illumination")
            .UseCommand("mit.party.fey_illumination")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p6_18580_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P6 株连（Magical/Raidwide/Lethal）· 野战治疗阵", "[H1] P6 Irresistible Grace (Magical Raidwide / Lethal) - Sacred Soil")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p6_18580_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P6 株连（Magical/Raidwide/Lethal）· 疾风怒涛之计 · Lv90技能，Lv80同步不可用", "[H2] P6 Irresistible Grace (Magical Raidwide / Lethal) - Expedient - Lv90 skill, N/A synced Lv80")
            .UseCommand("mit.party.expedient")
            .RetryUntilWindowEnd()
            .Confirm("expedient", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_18580_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P6 株连（Magical/Raidwide/Lethal）· 野战治疗阵", "[H2] P6 Irresistible Grace (Magical Raidwide / Lethal) - Sacred Soil")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p6_18580_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P6 株连（Magical/Raidwide/Lethal）· 炽天召唤", "[H2] P6 Irresistible Grace (Magical Raidwide / Lethal) - Summon Seraph")
            .UseCommand("mit.party.seraph")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p6_18579_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P6 加重诛罚（Magical/TankBuster/Lethal）· 深谋远虑之策(MT) · 豆子就绪时深谋远虑(MT)", "[H1] P6 Ordained Capital Punishment (Magical TankBuster / Lethal) - Excogitation [target=mt] - Excogitation if Aetherflow ready (MT)")
            .Run(TryExcogitationMt);

        plan.OnMechanic("p6_18579_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P6 加重诛罚（Magical/TankBuster/Lethal）· 深谋远虑之策(ST) · 豆子就绪时深谋远虑(ST)", "[H2] P6 Ordained Capital Punishment (Magical TankBuster / Lethal) - Excogitation [target=st] - Excogitation if Aetherflow ready (ST)")
            .Run(TryExcogitationSt);

        plan.OnMechanic("p6_18580_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P6 株连（Magical/Raidwide/Lethal）· 疾风怒涛之计 · Lv90技能，Lv80同步不可用", "[H1] P6 Irresistible Grace (Magical Raidwide / Lethal) - Expedient - Lv90 skill, N/A synced Lv80")
            .UseCommand("mit.party.expedient")
            .RetryUntilWindowEnd()
            .Confirm("expedient", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_18580_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P6 株连（Magical/Raidwide/Lethal）· 野战治疗阵", "[H1] P6 Irresistible Grace (Magical Raidwide / Lethal) - Sacred Soil")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p6_18580_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P6 株连（Magical/Raidwide/Lethal）· 炽天召唤", "[H1] P6 Irresistible Grace (Magical Raidwide / Lethal) - Summon Seraph")
            .UseCommand("mit.party.seraph")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p6_18580_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P6 株连（Magical/Raidwide/Lethal）· 异想的幻光", "[H2] P6 Irresistible Grace (Magical Raidwide / Lethal) - Fey Illumination")
            .UseCommand("mit.party.fey_illumination")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p6_18580_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P6 株连（Magical/Raidwide/Lethal）· 野战治疗阵", "[H2] P6 Irresistible Grace (Magical Raidwide / Lethal) - Sacred Soil")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();
    }

    private static void TryExcogitationMt(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.JobGauge?.Scholar is { Aetherflow: > 0 })
            ctx.InvokeCommand("mit.ally.excogitation", "target", TimelineValue.FromUtf8String("mt"));
    }

    private static void TryExcogitationSt(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.JobGauge?.Scholar is { Aetherflow: > 0 })
            ctx.InvokeCommand("mit.ally.excogitation", "target", TimelineValue.FromUtf8String("st"));
    }
}
