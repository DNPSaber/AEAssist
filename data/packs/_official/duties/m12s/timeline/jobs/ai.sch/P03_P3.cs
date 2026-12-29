using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M12S.Scholar;

public sealed class P03_P3Script : ITimelineJobScript
{
    private static readonly TimelineValue TargetMt = TimelineValue.FromUtf8String("mt");
    private static readonly TimelineValue TargetSt = TimelineValue.FromUtf8String("st");
    private static readonly TimelineValue TargetBossTarget = TimelineValue.FromUtf8String("boss_target");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 34849, 49849);
        plan.AllowBurstWindow("p3", 154849, 169849);
        plan.AllowBurstWindow("p3", 274849, 289849);
        plan.AllowBurstWindow("p3", 394849, 409849);
        plan.AllowBurstWindow("p3", 514849, 529849);
        plan.AllowBurstWindow("p3", 634849, 649849);

        plan.OnMechanic("p3_46376_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 境中奇焰 (Raidwide/Magical/Lethal) · 野战治疗阵（H1轴）", "[H1] Arcadia Aflame (Magical Raidwide / Lethal) - Sacred Soil (H1 rotation)")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46376_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 境中奇焰 (Raidwide/Magical/Lethal) · 野战治疗阵（H2轴）", "[H2] Arcadia Aflame (Magical Raidwide / Lethal) - Sacred Soil (H2 rotation)")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46304_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 强力魔法 (Raidwide/Magical/High) · 召唤炽天（H2轴）", "[H2] Mighty Magic (Magical Raidwide / High) - Summon Seraph (H2 rotation)")
            .UseCommand("mit.party.seraph")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46304_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 强力魔法 (MultiHit/Magical/High) · 野战治疗阵（H2轴）", "[H2] Mighty Magic (Magical MultiHit / High) - Sacred Soil (H2 rotation)")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46308_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 落火飞溅 (TankBuster/Magical/High) · 深谋远虑之策→boss_target", "[H1] Firefall Splash (Magical TankBuster / High) - Excogitation -> boss_target")
            .Run(TryExcogitationBossTarget);
        plan.OnMechanic("p3_46308_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 落火飞溅 (TankBuster/Magical/High) · 深谋远虑之策→boss_target", "[H2] Firefall Splash (Magical TankBuster / High) - Excogitation -> boss_target")
            .Run(TryExcogitationBossTarget);
        plan.OnMechanic("p3_46311_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 魔力爆发 (MultiHit/Magical/High) · 野战治疗阵（H1轴）", "[H1] Mana Burst (Magical MultiHit / High) - Sacred Soil (H1 rotation)")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46311_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 魔力爆发 (MultiHit/Magical/High) · 野战治疗阵（H2轴）", "[H2] Mana Burst (Magical MultiHit / High) - Sacred Soil (H2 rotation)")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46312_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 重猛击 (Raidwide/Magical/High) · 疾风怒涛（H2轴）", "[H2] Heavy Slam (Magical Raidwide / High) - Expedient (H2 rotation)")
            .UseCommand("mit.party.expedient")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46384_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 阴怒波 (Raidwide/Magical/High) · 异想的幻光（H2轴）", "[H2] Timeless Spite (Magical Raidwide / High) - Fey Illumination (H2 rotation)")
            .UseCommand("mit.party.fey_illumination")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46334_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 魔力扩散 (Raidwide/Magical/High) · 野战治疗阵（H2轴）", "[H2] Bloody Burst (Magical Raidwide / High) - Sacred Soil (H2 rotation)")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46376_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 境中奇焰 (Raidwide/Magical/Lethal) · 野战治疗阵（H1轴）", "[H1] Arcadia Aflame (Magical Raidwide / Lethal) - Sacred Soil (H1 rotation)")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46376_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 境中奇焰 (Raidwide/Magical/Lethal) · 野战治疗阵（H2轴）", "[H2] Arcadia Aflame (Magical Raidwide / Lethal) - Sacred Soil (H2 rotation)")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46369_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 双重飞踢 (TankBuster/Physical/Lethal) · 深谋远虑之策→mt", "[H1] Double Sobat (Physical TankBuster / Lethal) - Excogitation -> mt")
            .Run(TryExcogitationMt);
        plan.OnMechanic("p3_46369_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 双重飞踢 (TankBuster/Physical/Lethal) · 深谋远虑之策→st", "[H2] Double Sobat (Physical TankBuster / Lethal) - Excogitation -> st")
            .Run(TryExcogitationSt);
        plan.OnMechanic("p3_46374_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 魔力连击 (TankBuster/Magical/Lethal) · 生命回生法→mt", "[H1] Esoteric Finisher (Magical TankBuster / Lethal) - Protraction -> mt")
            .UseCommand("mit.ally.protraction", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46374_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 魔力连击 (TankBuster/Magical/Lethal) · 生命回生法→st", "[H2] Esoteric Finisher (Magical TankBuster / Lethal) - Protraction -> st")
            .UseCommand("mit.ally.protraction", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46345_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 境中奇梦 (Raidwide/Magical/Lethal) · 野战治疗阵（H2轴）", "[H2] Idyllic Dream (Magical Raidwide / Lethal) - Sacred Soil (H2 rotation)")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46322_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 林德布鲁姆陨石 (Raidwide/Magical/Lethal) · 疾风怒涛（H1轴）", "[H1] Lindwurm's Meteor (Magical Raidwide / Lethal) - Expedient (H1 rotation)")
            .UseCommand("mit.party.expedient")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46322_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 林德布鲁姆陨石 (Raidwide/Magical/Lethal) · 异想的幻光（H2轴）", "[H2] Lindwurm's Meteor (Magical Raidwide / Lethal) - Fey Illumination (H2 rotation)")
            .UseCommand("mit.party.fey_illumination")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46360_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 魔力爆发 (TankBuster/Magical/High) · 深谋远虑之策→boss_target", "[H1] Mana Burst (Magical TankBuster / High) - Excogitation -> boss_target")
            .Run(TryExcogitationBossTarget);
        plan.OnMechanic("p3_46360_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 魔力爆发 (TankBuster/Magical/High) · 深谋远虑之策→boss_target", "[H2] Mana Burst (Magical TankBuster / High) - Excogitation -> boss_target")
            .Run(TryExcogitationBossTarget);
        plan.OnMechanic("p3_46328_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 林德布鲁姆闪耀 (MultiHit/Magical/High) · 野战治疗阵（H2轴）", "[H2] Lindwurm's Glare (Magical MultiHit / High) - Sacred Soil (H2 rotation)")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46345_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 境中奇梦 (Raidwide/Magical/Lethal) · 野战治疗阵（H1轴）", "[H1] Idyllic Dream (Magical Raidwide / Lethal) - Sacred Soil (H1 rotation)")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46345_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 境中奇梦 (Raidwide/Magical/Lethal) · 野战治疗阵（H2轴）", "[H2] Idyllic Dream (Magical Raidwide / Lethal) - Sacred Soil (H2 rotation)")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46374_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 魔力连击 (TankBuster/Magical/Lethal) · 深谋远虑之策→mt", "[H1] Esoteric Finisher (Magical TankBuster / Lethal) - Excogitation -> mt")
            .Run(TryExcogitationMt);
        plan.OnMechanic("p3_46374_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 魔力连击 (TankBuster/Magical/Lethal) · 深谋远虑之策→st", "[H2] Esoteric Finisher (Magical TankBuster / Lethal) - Excogitation -> st")
            .Run(TryExcogitationSt);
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
