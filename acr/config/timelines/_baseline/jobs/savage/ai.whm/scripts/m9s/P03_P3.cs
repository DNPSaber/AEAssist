using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M9S.WhiteMage;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 97091, 112091);

        plan.OnMechanic("p3", "p3_45935_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 致命的闭幕曲 (魔法全屏/致命) · 节制10%团减+20%增疗", "[H1] P3 Finale Fatale (Magical Raidwide/Lethal) - Temperance")
            .UseCommand("mit.party.temperance")
            .RetryUntilWindowEnd()
            .Confirm("temperance", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_45942_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 共振波 (魔法多段/中伤) · 全大赦10%减伤与群疗增益", "[H1] P3 Blast Beat (Magical MultiHit/Med, 8 hits) - Plenary Indulgence")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3", "p3_45938_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 贪欲无厌 (魔法全屏/高伤) · 礼仪之铃离体群抬", "[H1] P3 Insatiable Thirst (Magical Raidwide/High) - Liturgy of the Bell")
            .Run(TryCastLiturgy);
        plan.OnMechanic("p3", "p3_45970_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 以太流失 (魔法多段/高伤) · 节制10%团减+20%增疗", "[H2] P3 Aetherletting (Magical MultiHit/High, 6 hits) - Temperance")
            .UseCommand("mit.party.temperance")
            .RetryUntilWindowEnd()
            .Confirm("temperance", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_45955_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 粗暴之雨 (魔法多段/中伤) · 全大赦10%减伤与群疗增益", "[H2] P3 Brutal Rain (Magical MultiHit/Med, 4 hits) - Plenary Indulgence")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3", "p3_45935_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 致命的闭幕曲 (魔法全屏/致命) · 礼仪之铃离体群抬", "[H2] P3 Finale Fatale (Magical Raidwide/Lethal) - Liturgy of the Bell")
            .Run(TryCastLiturgy);
        plan.OnMechanic("p3", "p3_45951_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 硬核之声 (魔法二连死刑/致命) · 水流幕15%单减(MT)", "[H1] P3 Hardcore (Magical TB/Lethal, 2 hits) - Aquaveil (MT)")
            .UseCommand("mit.ally.aquaveil", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3", "p3_45970_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 以太流失 (魔法死刑/高伤) · 神祝祷单体护盾(MT)", "[H1] P3 Aetherletting (Magical TB/High, 2 hits) - Divine Benison (MT)")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3", "p3_45951_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 硬核之声 (魔法二连死刑/致命) · 水流幕15%单减(ST)", "[H2] P3 Hardcore (Magical TB/Lethal, 2 hits) - Aquaveil (ST)")
            .UseCommand("mit.ally.aquaveil", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3", "p3_45970_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 以太流失 (魔法死刑/高伤) · 神祝祷单体护盾(ST)", "[H2] P3 Aetherletting (Magical TB/High, 2 hits) - Divine Benison (ST)")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();
    }

    private static void TryCastLiturgy(in CombatFrame frame, ITimelineJobContext ctx)
    {
        ctx.InvokeCommand("mit.party.liturgy");
    }
}
