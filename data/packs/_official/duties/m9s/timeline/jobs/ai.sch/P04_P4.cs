using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M9S.Scholar;

public sealed class P04_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 74607, 89607);
        plan.AllowBurstWindow("p4", 194607, 209607);

        plan.OnMechanic("p4", "p4_45956_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 魅亡之音1 (魔法全屏/高伤) · 野战治疗阵10%群减与缓回", "[H2] P4 Killer Voice 1 (Magical Raidwide/High) - Sacred Soil")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4", "p4_45926_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 施虐的尖啸 (魔法全屏/高伤) · 野战治疗阵10%群减与缓回", "[H2] P4 Sadistic Screech (Magical Raidwide/High) - Sacred Soil")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4", "p4_45983_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 音速集聚2 (魔法全屏/高伤) · 野战治疗阵10%群减与缓回", "[H2] P4 Ultrasonic Amp 2 (Magical Raidwide/High, 4 hits) - Sacred Soil")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4", "p4_45955_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 粗暴之雨 (魔法收尾AOE/中伤) · 野战治疗阵10%群减与缓回", "[H2] P4 Brutal Rain (Magical Raidwide/Med, finale) - Sacred Soil")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4", "p4_45936_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 致命的闭幕曲 (魔法全屏/致命) · 召唤炽天准备慰藉双群盾", "[H2] P4 Finale Fatale (Magical Raidwide/Lethal) - Summon Seraph")
            .UseCommand("mit.party.seraph")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4", "p4_45956_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 魅亡之音2 (魔法全屏/高伤) · 异想的幻光(魔法减伤)", "[H2] P4 Killer Voice 2 (Magical Raidwide/High) - Fey Illumination (magic)")
            .UseCommand("mit.party.fey_illumination")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4", "p4_45985_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 血锁牢狱 (魔法全屏/高伤) · 异想的幻光(魔法减伤)", "[H2] P4 Bloody Bondage (Magical Raidwide/High, 2 hits) - Fey Illumination (magic)")
            .UseCommand("mit.party.fey_illumination")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4", "p4_45982_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 音速流散 (魔法全屏/高伤) · 疾风怒涛10%群减与疾跑", "[H2] P4 Ultrasonic Spread (Magical Raidwide/High, 2 hits) - Expedient")
            .UseCommand("mit.party.expedient")
            .RetryUntilWindowEnd()
            .Confirm("expedient", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4", "p4_45933_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 全场杀伤 (魔法全屏/高伤) · 炽天附体全团瞬发盾与HoT", "[H2] P4 Crowd Kill (Magical Raidwide/High) - Seraphism")
            .UseCommand("mit.party.seraphism")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4", "p4_45956_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 魅亡之音2 (魔法全屏/高伤) · 野战治疗阵10%群减与缓回", "[H1] P4 Killer Voice 2 (Magical Raidwide/High) - Sacred Soil")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4", "p4_45936_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 致命的闭幕曲 (魔法全屏/致命) · 野战治疗阵10%群减与缓回", "[H1] P4 Finale Fatale (Magical Raidwide/Lethal) - Sacred Soil")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4", "p4_45985_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 血锁牢狱 (魔法全屏/高伤) · 野战治疗阵10%群减与缓回", "[H1] P4 Bloody Bondage (Magical Raidwide/High, 2 hits) - Sacred Soil")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4", "p4_45936_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 致命的闭幕曲 (魔法全屏/致命) · 召唤炽天准备慰藉双群盾", "[H1] P4 Finale Fatale (Magical Raidwide/Lethal) - Summon Seraph")
            .UseCommand("mit.party.seraph")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4", "p4_45982_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 音速流散 (魔法全屏/高伤) · 疾风怒涛10%群减与疾跑", "[H1] P4 Ultrasonic Spread (Magical Raidwide/High, 2 hits) - Expedient")
            .UseCommand("mit.party.expedient")
            .RetryUntilWindowEnd()
            .Confirm("expedient", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4", "p4_45963_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 掉落1 (物理坦克塔死刑/中伤) · 豆子就绪时深谋远虑(MT)", "[H1] P4 Plummet 1 (Physical TB/Med, 2 hits) - Excogitation if Aetherflow ready (MT)")
            .Run(TryExcogitationMt);
        plan.OnMechanic("p4", "p4_47235_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 音速流散1 (魔法死刑/致命) · 豆子就绪时深谋远虑(MT)", "[H1] P4 Ultrasonic Spread 1 (Magical TB/Lethal) - Excogitation if Aetherflow ready (MT)")
            .Run(TryExcogitationMt);
        plan.OnMechanic("p4", "p4_45987_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 爆炸 (魔法死刑/高伤) · 豆子就绪时深谋远虑(MT)", "[H1] P4 Explosion (Magical TB/High) - Excogitation if Aetherflow ready (MT)")
            .Run(TryExcogitationMt);
        plan.OnMechanic("p4", "p4_45963_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 掉落2 (物理坦克塔死刑/中伤) · 生命回生法(MT)", "[H1] P4 Plummet 2 (Physical TB/Med, 2 hits) - Protraction (MT)")
            .UseCommand("mit.ally.protraction", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd()
            .Confirm("protraction", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4", "p4_47235_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 音速流散2 (魔法死刑/致命) · 生命回生法(MT)", "[H1] P4 Ultrasonic Spread 2 (Magical TB/Lethal) - Protraction (MT)")
            .UseCommand("mit.ally.protraction", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd()
            .Confirm("protraction", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4", "p4_45963_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 掉落1 (物理坦克塔死刑/中伤) · 豆子就绪时深谋远虑(ST)", "[H2] P4 Plummet 1 (Physical TB/Med, 2 hits) - Excogitation if Aetherflow ready (ST)")
            .Run(TryExcogitationSt);
        plan.OnMechanic("p4", "p4_47235_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 音速流散1 (魔法死刑/致命) · 豆子就绪时深谋远虑(ST)", "[H2] P4 Ultrasonic Spread 1 (Magical TB/Lethal) - Excogitation if Aetherflow ready (ST)")
            .Run(TryExcogitationSt);
        plan.OnMechanic("p4", "p4_45987_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 爆炸 (魔法死刑/高伤) · 豆子就绪时深谋远虑(ST)", "[H2] P4 Explosion (Magical TB/High) - Excogitation if Aetherflow ready (ST)")
            .Run(TryExcogitationSt);
        plan.OnMechanic("p4", "p4_45963_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 掉落2 (物理坦克塔死刑/中伤) · 生命回生法(ST)", "[H2] P4 Plummet 2 (Physical TB/Med, 2 hits) - Protraction (ST)")
            .UseCommand("mit.ally.protraction", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd()
            .Confirm("protraction", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4", "p4_47235_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 音速流散2 (魔法死刑/致命) · 生命回生法(ST)", "[H2] P4 Ultrasonic Spread 2 (Magical TB/Lethal) - Protraction (ST)")
            .UseCommand("mit.ally.protraction", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd()
            .Confirm("protraction", timeoutMs: 4000, phaseBound: true);
    }

    private static void TryExcogitationMt(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.JobGauge?.Scholar is { Aetherflow: > 0 })
        {
            ctx.InvokeCommand("mit.ally.excogitation", "target", TimelineValue.FromUtf8String("mt"));
        }
    }

    private static void TryExcogitationSt(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.JobGauge?.Scholar is { Aetherflow: > 0 })
        {
            ctx.InvokeCommand("mit.ally.excogitation", "target", TimelineValue.FromUtf8String("st"));
        }
    }
}
