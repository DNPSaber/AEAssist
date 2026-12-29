using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Tea.Scholar;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 20000);
        plan.AllowBurstWindow("p1", 125000, 140000);

        plan.OnMechanic("p1_18864_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P1 流体摆动（Physical/TankBuster/High）· 生命回生法(MT) · Lv86技能，Lv80同步不可用", "[H1] P1 Fluid Swing (Physical TankBuster / High) - Protraction [target=mt] - Lv86 skill, N/A synced Lv80")
            .UseCommand("mit.ally.protraction", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_18864_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P1 流体摆动（Physical/TankBuster/High）· 生命回生法(ST) · Lv86技能，Lv80同步不可用", "[H2] P1 Fluid Swing (Physical TankBuster / High) - Protraction [target=st] - Lv86 skill, N/A synced Lv80")
            .UseCommand("mit.ally.protraction", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_18470_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P1 倾泻（Magical/Raidwide/High）· 野战治疗阵", "[H1] P1 Cascade (Magical Raidwide / High) - Sacred Soil")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_18864_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P1 流体摆动（Physical/TankBuster/High）· 深谋远虑之策(MT) · 豆子就绪时深谋远虑(MT)", "[H1] P1 Fluid Swing (Physical TankBuster / High) - Excogitation [target=mt] - Excogitation if Aetherflow ready (MT)")
            .Run(TryExcogitationMt);

        plan.OnMechanic("p1_18864_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P1 流体摆动（Physical/TankBuster/High）· 深谋远虑之策(ST) · 豆子就绪时深谋远虑(ST)", "[H2] P1 Fluid Swing (Physical TankBuster / High) - Excogitation [target=st] - Excogitation if Aetherflow ready (ST)")
            .Run(TryExcogitationSt);

        plan.OnMechanic("p1_18870_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P1 万变水波（Magical/MultiHit/Lethal）· 异想的幻光", "[H1] P1 Protean Wave (Magical MultiHit / Lethal) - Fey Illumination")
            .UseCommand("mit.party.fey_illumination")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_18870_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P1 万变水波（Magical/MultiHit/Lethal）· 炽天召唤", "[H1] P1 Protean Wave (Magical MultiHit / Lethal) - Summon Seraph")
            .UseCommand("mit.party.seraph")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_18870_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P1 万变水波（Magical/MultiHit/Lethal）· 疾风怒涛之计 · Lv90技能，Lv80同步不可用", "[H2] P1 Protean Wave (Magical MultiHit / Lethal) - Expedient - Lv90 skill, N/A synced Lv80")
            .UseCommand("mit.party.expedient")
            .RetryUntilWindowEnd()
            .Confirm("expedient", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_18870_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P1 万变水波（Magical/MultiHit/Lethal）· 野战治疗阵", "[H2] P1 Protean Wave (Magical MultiHit / Lethal) - Sacred Soil")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_18471_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P1 排水（Magical/TankBuster/High）· 生命回生法(MT) · Lv86技能，Lv80同步不可用", "[H1] P1 Drainage (Magical TankBuster / High) - Protraction [target=mt] - Lv86 skill, N/A synced Lv80")
            .UseCommand("mit.ally.protraction", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_18471_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P1 排水（Magical/TankBuster/High）· 生命回生法(ST) · Lv86技能，Lv80同步不可用", "[H2] P1 Drainage (Magical TankBuster / High) - Protraction [target=st] - Lv86 skill, N/A synced Lv80")
            .UseCommand("mit.ally.protraction", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_18470_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P1 倾泻（Magical/Raidwide/Lethal）· 疾风怒涛之计 · Lv90技能，Lv80同步不可用", "[H1] P1 Cascade (Magical Raidwide / Lethal) - Expedient - Lv90 skill, N/A synced Lv80")
            .UseCommand("mit.party.expedient")
            .RetryUntilWindowEnd()
            .Confirm("expedient", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_18470_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P1 倾泻（Magical/Raidwide/Lethal）· 野战治疗阵", "[H1] P1 Cascade (Magical Raidwide / Lethal) - Sacred Soil")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_18470_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P1 倾泻（Magical/Raidwide/Lethal）· 异想的幻光", "[H2] P1 Cascade (Magical Raidwide / Lethal) - Fey Illumination")
            .UseCommand("mit.party.fey_illumination")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_18470_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P1 倾泻（Magical/Raidwide/Lethal）· 野战治疗阵", "[H2] P1 Cascade (Magical Raidwide / Lethal) - Sacred Soil")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_18470_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P1 倾泻（Magical/Raidwide/Lethal）· 炽天召唤", "[H2] P1 Cascade (Magical Raidwide / Lethal) - Summon Seraph")
            .UseCommand("mit.party.seraph")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_18484_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 1500)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P1 阿尔法之剑（Physical/Knockback/Medium）· 防击退 · 运动会防击退（按数字号时机微调）", "[H1] P1 Alpha Sword (Physical Knockback / Medium) - Anti-KB - anti-KB (adjust per LC/Wormhole number)")
            .UseCommand("util.anti_kb");

        plan.OnMechanic("p1_18484_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 1500)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P1 阿尔法之剑（Physical/Knockback/Medium）· 防击退 · 运动会防击退（按数字号时机微调）", "[H2] P1 Alpha Sword (Physical Knockback / Medium) - Anti-KB - anti-KB (adjust per LC/Wormhole number)")
            .UseCommand("util.anti_kb");

        plan.OnMechanic("p1_18516_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P1 正义飞踢（Magical/Raidwide/High）· 野战治疗阵", "[H2] P1 J Kick (Magical Raidwide / High) - Sacred Soil")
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
