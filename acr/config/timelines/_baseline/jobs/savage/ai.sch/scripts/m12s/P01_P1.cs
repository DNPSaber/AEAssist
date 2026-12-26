using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M12S.Scholar;

public sealed class P01_P1Script : ITimelineJobScript
{
    private static readonly TimelineValue TargetMt = TimelineValue.FromUtf8String("mt");
    private static readonly TimelineValue TargetSt = TimelineValue.FromUtf8String("st");
    private static readonly TimelineValue TargetBossTarget = TimelineValue.FromUtf8String("boss_target");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 20000);
        plan.AllowBurstWindow("p1", 125000, 140000);

        plan.OnMechanic("p1_46295_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 补天之手 (Raidwide/Magical/Lethal) · 野战治疗阵（H1轴）", "[H1] The Fixer (Magical Raidwide / Lethal) - Sacred Soil (H1 rotation)")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1_46295_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 补天之手 (Raidwide/Magical/Lethal) · 野战治疗阵（H2轴）", "[H2] The Fixer (Magical Raidwide / Lethal) - Sacred Soil (H2 rotation)")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1_46230_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 致命灾变 (TankBuster/Magical/High) · 生命回生法→mt", "[H1] Mortal Slayer (Magical TankBuster / High) - Protraction -> mt")
            .UseCommand("mit.ally.protraction", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1_46230_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 致命灾变 (TankBuster/Magical/High) · 生命回生法→st", "[H2] Mortal Slayer (Magical TankBuster / High) - Protraction -> st")
            .UseCommand("mit.ally.protraction", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1_46232_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 致命灾变 (TankBuster/Magical/Lethal) · 深谋远虑之策→mt", "[H1] Mortal Slayer (Magical TankBuster / Lethal) - Excogitation -> mt")
            .Run(TryExcogitationMt);
        plan.OnMechanic("p1_46232_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 致命灾变 (TankBuster/Magical/Lethal) · 深谋远虑之策→st", "[H2] Mortal Slayer (Magical TankBuster / Lethal) - Excogitation -> st")
            .Run(TryExcogitationSt);
        plan.OnMechanic("p1_46254_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 细胞轰炸 (Raidwide/Magical/Lethal) · 野战治疗阵（H2轴）", "[H2] Fourth-wall Fusion (Magical Raidwide / Lethal) - Sacred Soil (H2 rotation)")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1_46294_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 脏腑爆裂 (TankBuster/Magical/Lethal) · 深谋远虑之策→mt", "[H1] Visceral Burst (Magical TankBuster / Lethal) - Excogitation -> mt")
            .Run(TryExcogitationMt);
        plan.OnMechanic("p1_46294_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 脏腑爆裂 (TankBuster/Magical/Lethal) · 深谋远虑之策→st", "[H2] Visceral Burst (Magical TankBuster / Lethal) - Excogitation -> st")
            .Run(TryExcogitationSt);
        plan.OnMechanic("p1_46295_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 补天之手 (Raidwide/Magical/Lethal) · 疾风怒涛（H1轴）", "[H1] The Fixer (Magical Raidwide / Lethal) - Expedient (H1 rotation)")
            .UseCommand("mit.party.expedient")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1_46295_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 补天之手 (Raidwide/Magical/Lethal) · 异想的幻光（H2轴）", "[H2] The Fixer (Magical Raidwide / Lethal) - Fey Illumination (H2 rotation)")
            .UseCommand("mit.party.fey_illumination")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1_46260_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 细胞爆炸 (TankBuster/Magical/High) · 深谋远虑之策→boss_target", "[H1] Dramatic Lysis (Magical TankBuster / High) - Excogitation -> boss_target")
            .Run(TryExcogitationBossTarget);
        plan.OnMechanic("p1_46260_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 细胞爆炸 (TankBuster/Magical/High) · 深谋远虑之策→boss_target", "[H2] Dramatic Lysis (Magical TankBuster / High) - Excogitation -> boss_target")
            .Run(TryExcogitationBossTarget);
        plan.OnMechanic("p1_46260_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 细胞爆炸 (TankBuster/Magical/High) · 生命回生法→boss_target", "[H1] Dramatic Lysis (Magical TankBuster / High) - Protraction -> boss_target")
            .UseCommand("mit.ally.protraction", "target", TimelineValue.FromUtf8String("boss_target"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1_46260_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 细胞爆炸 (TankBuster/Magical/High) · 生命回生法→boss_target", "[H2] Dramatic Lysis (Magical TankBuster / High) - Protraction -> boss_target")
            .UseCommand("mit.ally.protraction", "target", TimelineValue.FromUtf8String("boss_target"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1_47558_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 溅血 (Raidwide/Magical/High) · 炽天附体（H2轴）", "[H2] Splattershed (Magical Raidwide / High) - Seraphism (H2 rotation)")
            .UseCommand("mit.party.seraphism")
            .RetryUntilWindowEnd();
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

    private static void TryExcogitationBossTarget(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.JobGauge?.Scholar is { Aetherflow: > 0 })
            ctx.InvokeCommand("mit.ally.excogitation", "target", TargetBossTarget);
    }
}
