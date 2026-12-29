using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Tea.Scholar;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 92805, 107805);

        plan.OnMechanic("p2_18487_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P2 光子炮（Magical/MultiHit/Lethal）· 异想的幻光", "[H1] P2 Photon (Magical MultiHit / Lethal) - Fey Illumination")
            .UseCommand("mit.party.fey_illumination")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_18487_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P2 光子炮（Magical/MultiHit/Lethal）· 野战治疗阵", "[H1] P2 Photon (Magical MultiHit / Lethal) - Sacred Soil")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_18487_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P2 光子炮（Magical/MultiHit/Lethal）· 炽天召唤", "[H1] P2 Photon (Magical MultiHit / Lethal) - Summon Seraph")
            .UseCommand("mit.party.seraph")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_18487_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P2 光子炮（Magical/MultiHit/Lethal）· 疾风怒涛之计 · Lv90技能，Lv80同步不可用", "[H2] P2 Photon (Magical MultiHit / Lethal) - Expedient - Lv90 skill, N/A synced Lv80")
            .UseCommand("mit.party.expedient")
            .RetryUntilWindowEnd()
            .Confirm("expedient", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_18487_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P2 光子炮（Magical/MultiHit/Lethal）· 野战治疗阵", "[H2] P2 Photon (Magical MultiHit / Lethal) - Sacred Soil")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_18497_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P2 冲击雷（Magical/TankBuster/High）· 深谋远虑之策(MT) · 豆子就绪时深谋远虑(MT)", "[H1] P2 Crashing Thunder (Magical TankBuster / High) - Excogitation [target=mt] - Excogitation if Aetherflow ready (MT)")
            .Run(TryExcogitationMt);

        plan.OnMechanic("p2_18497_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P2 冲击雷（Magical/TankBuster/High）· 深谋远虑之策(ST) · 豆子就绪时深谋远虑(ST)", "[H2] P2 Crashing Thunder (Magical TankBuster / High) - Excogitation [target=st] - Excogitation if Aetherflow ready (ST)")
            .Run(TryExcogitationSt);

        plan.OnMechanic("p2_18496_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P2 冲击波（Magical/Raidwide/High）· 野战治疗阵", "[H1] P2 Crashing Wave (Magical Raidwide / High) - Sacred Soil")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_18882_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P2 龙卷风（Magical/Raidwide/High）· 疾风怒涛之计 · Lv90技能，Lv80同步不可用", "[H1] P2 Whirlwind (Magical Raidwide / High) - Expedient - Lv90 skill, N/A synced Lv80")
            .UseCommand("mit.party.expedient")
            .RetryUntilWindowEnd()
            .Confirm("expedient", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_18882_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P2 龙卷风（Magical/Raidwide/High）· 异想的幻光", "[H2] P2 Whirlwind (Magical Raidwide / High) - Fey Illumination")
            .UseCommand("mit.party.fey_illumination")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_18882_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P2 龙卷风（Magical/Raidwide/High）· 野战治疗阵", "[H2] P2 Whirlwind (Magical Raidwide / High) - Sacred Soil")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_18882_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P2 龙卷风（Magical/Raidwide/High）· 炽天召唤", "[H2] P2 Whirlwind (Magical Raidwide / High) - Summon Seraph")
            .UseCommand("mit.party.seraph")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_18497_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P2 冲击雷（Magical/TankBuster/High）· 深谋远虑之策(MT) · 豆子就绪时深谋远虑(MT)", "[H1] P2 Crashing Thunder (Magical TankBuster / High) - Excogitation [target=mt] - Excogitation if Aetherflow ready (MT)")
            .Run(TryExcogitationMt);

        plan.OnMechanic("p2_18497_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P2 冲击雷（Magical/TankBuster/High）· 深谋远虑之策(ST) · 豆子就绪时深谋远虑(ST)", "[H2] P2 Crashing Thunder (Magical TankBuster / High) - Excogitation [target=st] - Excogitation if Aetherflow ready (ST)")
            .Run(TryExcogitationSt);

        plan.OnMechanic("p2_18503_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P2 双重火箭飞拳（Physical/TankBuster/Lethal）· 生命回生法(MT) · Lv86技能，Lv80同步不可用", "[H1] P2 Double Rocket Punch (Physical TankBuster / Lethal) - Protraction [target=mt] - Lv86 skill, N/A synced Lv80")
            .UseCommand("mit.ally.protraction", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_18503_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P2 双重火箭飞拳（Physical/TankBuster/Lethal）· 生命回生法(ST) · Lv86技能，Lv80同步不可用", "[H2] P2 Double Rocket Punch (Physical TankBuster / Lethal) - Protraction [target=st] - Lv86 skill, N/A synced Lv80")
            .UseCommand("mit.ally.protraction", "target", TimelineValue.FromUtf8String("st"))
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
