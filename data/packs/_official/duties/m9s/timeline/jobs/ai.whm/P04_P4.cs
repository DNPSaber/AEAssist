using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M9S.WhiteMage;

public sealed class P04_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 74607, 89607);
        plan.AllowBurstWindow("p4", 194607, 209607);

        plan.OnMechanic("p4", "p4_45936_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 致命的闭幕曲 (魔法全屏/致命) · 节制10%团减+20%增疗", "[H1] P4 Finale Fatale (Magical Raidwide/Lethal) - Temperance")
            .UseCommand("mit.party.temperance")
            .RetryUntilWindowEnd()
            .Confirm("temperance", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4", "p4_45956_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 魅亡之音1 (魔法全屏/高伤) · 全大赦10%减伤与群疗增益", "[H1] P4 Killer Voice 1 (Magical Raidwide/High) - Plenary Indulgence")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4", "p4_45933_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 全场杀伤 (魔法全屏/高伤) · 全大赦10%减伤与群疗增益", "[H1] P4 Crowd Kill (Magical Raidwide/High) - Plenary Indulgence")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4", "p4_45983_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 音速集聚2 (魔法全屏/高伤) · 全大赦10%减伤与群疗增益", "[H1] P4 Ultrasonic Amp 2 (Magical Raidwide/High, 4 hits) - Plenary Indulgence")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4", "p4_45955_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 粗暴之雨 (魔法收尾AOE/中伤) · 全大赦10%减伤与群疗增益", "[H1] P4 Brutal Rain (Magical Raidwide/Med, finale) - Plenary Indulgence")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4", "p4_45985_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 血锁牢狱 (魔法全屏/高伤) · 礼仪之铃离体群抬", "[H1] P4 Bloody Bondage (Magical Raidwide/High, 2 hits) - Liturgy of the Bell")
            .Run(TryCastLiturgy);
        plan.OnMechanic("p4", "p4_45926_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 施虐的尖啸 (魔法全屏/高伤) · 节制10%团减+20%增疗", "[H2] P4 Sadistic Screech (Magical Raidwide/High) - Temperance")
            .UseCommand("mit.party.temperance")
            .RetryUntilWindowEnd()
            .Confirm("temperance", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4", "p4_45956_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 魅亡之音2 (魔法全屏/高伤) · 全大赦10%减伤与群疗增益", "[H2] P4 Killer Voice 2 (Magical Raidwide/High) - Plenary Indulgence")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4", "p4_45936_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 致命的闭幕曲 (魔法全屏/致命) · 全大赦10%减伤与群疗增益", "[H2] P4 Finale Fatale (Magical Raidwide/Lethal) - Plenary Indulgence")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4", "p4_45985_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 血锁牢狱 (魔法全屏/高伤) · 全大赦10%减伤与群疗增益", "[H2] P4 Bloody Bondage (Magical Raidwide/High, 2 hits) - Plenary Indulgence")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4", "p4_45982_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 音速流散 (魔法全屏/高伤) · 礼仪之铃离体群抬", "[H2] P4 Ultrasonic Spread (Magical Raidwide/High, 2 hits) - Liturgy of the Bell")
            .Run(TryCastLiturgy);
        plan.OnMechanic("p4", "p4_45963_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 掉落1 (物理坦克塔死刑/中伤) · 水流幕15%单减(MT)", "[H1] P4 Plummet 1 (Physical TB/Med, 2 hits) - Aquaveil (MT)")
            .UseCommand("mit.ally.aquaveil", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4", "p4_47235_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 音速流散1 (魔法死刑/致命) · 水流幕15%单减(MT)", "[H1] P4 Ultrasonic Spread 1 (Magical TB/Lethal) - Aquaveil (MT)")
            .UseCommand("mit.ally.aquaveil", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4", "p4_45987_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 爆炸 (魔法死刑/高伤) · 水流幕15%单减(MT)", "[H1] P4 Explosion (Magical TB/High) - Aquaveil (MT)")
            .UseCommand("mit.ally.aquaveil", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4", "p4_45963_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 掉落2 (物理坦克塔死刑/中伤) · 神祝祷单体护盾(MT)", "[H1] P4 Plummet 2 (Physical TB/Med, 2 hits) - Divine Benison (MT)")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4", "p4_47235_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 音速流散2 (魔法死刑/致命) · 神祝祷单体护盾(MT)", "[H1] P4 Ultrasonic Spread 2 (Magical TB/Lethal) - Divine Benison (MT)")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4", "p4_45963_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 掉落1 (物理坦克塔死刑/中伤) · 水流幕15%单减(ST)", "[H2] P4 Plummet 1 (Physical TB/Med, 2 hits) - Aquaveil (ST)")
            .UseCommand("mit.ally.aquaveil", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4", "p4_47235_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 音速流散1 (魔法死刑/致命) · 水流幕15%单减(ST)", "[H2] P4 Ultrasonic Spread 1 (Magical TB/Lethal) - Aquaveil (ST)")
            .UseCommand("mit.ally.aquaveil", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4", "p4_45987_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 爆炸 (魔法死刑/高伤) · 水流幕15%单减(ST)", "[H2] P4 Explosion (Magical TB/High) - Aquaveil (ST)")
            .UseCommand("mit.ally.aquaveil", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4", "p4_45963_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 掉落2 (物理坦克塔死刑/中伤) · 神祝祷单体护盾(ST)", "[H2] P4 Plummet 2 (Physical TB/Med, 2 hits) - Divine Benison (ST)")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4", "p4_47235_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 音速流散2 (魔法死刑/致命) · 神祝祷单体护盾(ST)", "[H2] P4 Ultrasonic Spread 2 (Magical TB/Lethal) - Divine Benison (ST)")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();
    }

    private static void TryCastLiturgy(in CombatFrame frame, ITimelineJobContext ctx)
    {
        ctx.InvokeCommand("mit.party.liturgy");
    }
}
