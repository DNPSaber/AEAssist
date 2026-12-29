using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M12S.Scholar;

public sealed class P02_P2Script : ITimelineJobScript
{
    private static readonly TimelineValue TargetMt = TimelineValue.FromUtf8String("mt");
    private static readonly TimelineValue TargetSt = TimelineValue.FromUtf8String("st");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 34849, 49849);
        plan.AllowBurstWindow("p2", 154849, 169849);

        plan.OnMechanic("p2_46251_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 分裂灾变 (TankBuster/Magical/Lethal) · 深谋远虑之策→mt", "[H1] Split Scourge (Magical TankBuster / Lethal) - Excogitation -> mt")
            .Run(TryExcogitationMt);
        plan.OnMechanic("p2_46251_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 分裂灾变 (TankBuster/Magical/Lethal) · 深谋远虑之策→st", "[H2] Split Scourge (Magical TankBuster / Lethal) - Excogitation -> st")
            .Run(TryExcogitationSt);
        plan.OnMechanic("p2_46295_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 补天之手 (Raidwide/Magical/Lethal) · 野战治疗阵（H1轴）", "[H1] The Fixer (Magical Raidwide / Lethal) - Sacred Soil (H1 rotation)")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2_46295_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 补天之手 (Raidwide/Magical/Lethal) · 野战治疗阵（H2轴）", "[H2] The Fixer (Magical Raidwide / Lethal) - Sacred Soil (H2 rotation)")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2_46237_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 极饿伸展 (Raidwide/Magical/Lethal) · 召唤炽天（H2轴）", "[H2] Ravenous Reach (Magical Raidwide / Lethal) - Summon Seraph (H2 rotation)")
            .UseCommand("mit.party.seraph")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2_46230_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 致命灾变 (TankBuster/Magical/High) · 生命回生法→mt", "[H1] Mortal Slayer (Magical TankBuster / High) - Protraction -> mt")
            .UseCommand("mit.ally.protraction", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2_46230_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 致命灾变 (TankBuster/Magical/High) · 生命回生法→st", "[H2] Mortal Slayer (Magical TankBuster / High) - Protraction -> st")
            .UseCommand("mit.ally.protraction", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2_46232_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 致命灾变 (TankBuster/Magical/Lethal) · 深谋远虑之策→mt", "[H1] Mortal Slayer (Magical TankBuster / Lethal) - Excogitation -> mt")
            .Run(TryExcogitationMt);
        plan.OnMechanic("p2_46232_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 致命灾变 (TankBuster/Magical/Lethal) · 深谋远虑之策→st", "[H2] Mortal Slayer (Magical TankBuster / Lethal) - Excogitation -> st")
            .Run(TryExcogitationSt);
        plan.OnMechanic("p2_44489_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 喋血 (Raidwide/Magical/Lethal) · 野战治疗阵（H1轴）", "[H1] Slaughtershed (Magical Raidwide / Lethal) - Sacred Soil (H1 rotation)")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2_44489_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 喋血 (Raidwide/Magical/Lethal) · 野战治疗阵（H2轴）", "[H2] Slaughtershed (Magical Raidwide / Lethal) - Sacred Soil (H2 rotation)")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2_44489_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 喋血 (Raidwide/Magical/Lethal) · 异想的幻光（H2轴）", "[H2] Slaughtershed (Magical Raidwide / Lethal) - Fey Illumination (H2 rotation)")
            .UseCommand("mit.party.fey_illumination")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2_47559_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("追猎重击 (P2末尾击退) · 沉稳咏唱防击退", "P2 Raptor Knuckles (Physical Knockback / Medium) - Surecast (knockback immunity)")
            .UseCommand("util.anti_kb")
            .Confirm("surecast", timeoutMs: 4000, phaseBound: true);
    }

    private static void TryExcogitationMt(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.JobGauge?.Scholar is { Aetherflow: > 0 })
            ctx.InvokeCommand("mit.ally.excogitation", "target", TargetMt);
    }

    private static void TryExcogitationSt(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.JobGauge?.Scholar is { Aetherflow: > 0 })
            ctx.InvokeCommand("mit.ally.excogitation", "target", TargetSt);
    }
}
