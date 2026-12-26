using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M9S.WhiteMage;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 20000);

        plan.OnMechanic("p1", "p1_45956_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 魅亡之音 (魔法全屏/高伤) · 节制10%团减+20%增疗", "[H1] P1 Killer Voice (Magical Raidwide/High) - Temperance")
            .UseCommand("mit.party.temperance")
            .RetryUntilWindowEnd()
            .Confirm("temperance", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1", "p1_45942_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 共振波 (魔法多段/中伤) · 全大赦10%减伤与群疗增益", "[H1] P1 Blast Beat (Magical MultiHit/Med, 12 hits) - Plenary Indulgence")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1", "p1_45926_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 施虐的尖啸 (魔法全屏/高伤) · 礼仪之铃离体群抬", "[H1] P1 Sadistic Screech (Magical Raidwide/High) - Liturgy of the Bell")
            .Run(TryCastLiturgy);
        plan.OnMechanic("p1", "p1_45955_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 粗暴之雨 (魔法多段/中伤) · 节制10%团减+20%增疗", "[H2] P1 Brutal Rain (Magical MultiHit/Med, 3 hits) - Temperance")
            .UseCommand("mit.party.temperance")
            .RetryUntilWindowEnd()
            .Confirm("temperance", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1", "p1_45926_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 施虐的尖啸 (魔法全屏/高伤) · 全大赦10%减伤与群疗增益", "[H2] P1 Sadistic Screech (Magical Raidwide/High) - Plenary Indulgence")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1", "p1_45951_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 硬核之声 (魔法二连死刑/致命) · 水流幕15%单减(MT)", "[H1] P1 Hardcore (Magical TB/Lethal, 2 hits) - Aquaveil (MT)")
            .UseCommand("mit.ally.aquaveil", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1", "p1_45951_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 硬核之声 (魔法二连死刑/致命) · 水流幕15%单减(ST)", "[H2] P1 Hardcore (Magical TB/Lethal, 2 hits) - Aquaveil (ST)")
            .UseCommand("mit.ally.aquaveil", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();
    }

    private static void TryCastLiturgy(in CombatFrame frame, ITimelineJobContext ctx)
    {
        ctx.InvokeCommand("mit.party.liturgy");
    }
}
