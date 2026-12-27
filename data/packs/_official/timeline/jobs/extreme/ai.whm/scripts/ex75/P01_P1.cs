using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex75.WhiteMage;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 20000);
        plan.AllowBurstWindow("p1", 125000, 140000);

        plan.OnMechanic("p1", "p1_49984_1", TimelineAnchor.Impact, leadMs: 5500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 回归重波动 (魔法全屏/致命) · 礼仪之铃离体群抬", "[H1] P1 Great Return to Nothing (Magical Raidwide/Lethal) - Liturgy of the Bell")
            .Run(TryCastLiturgy);
        plan.OnMechanic("p1", "p1_49984_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 回归重波动 (魔法全屏/致命) · 全大赦10%减伤增疗", "[H1] P1 Great Return to Nothing (Magical Raidwide/Lethal) - Plenary Indulgence")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd()
            .Confirm("plenary-indulgence", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1", "p1_50044_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 深度冻结 (魔法2连全屏/致命) · 节制10%团减+20%增疗", "[H1] P1 Deep Freeze (Magical Raidwide/Lethal, 2 hits) - Temperance")
            .UseCommand("mit.party.temperance")
            .RetryUntilWindowEnd()
            .Confirm("temperance", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1", "p1_50044_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 深度冻结 (魔法2连全屏/致命) · 全大赦10%减伤增疗", "[H1] P1 Deep Freeze (Magical Raidwide/Lethal, 2 hits) - Plenary Indulgence")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd()
            .Confirm("plenary-indulgence", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1", "p1_50042_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 核心熔毁 (魔法8连分摊/高伤) · 全大赦10%减伤增疗", "[H2] P1 Meltdown (Magical MultiHit/High, 8 hits) - Plenary Indulgence")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd()
            .Confirm("plenary-indulgence", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1", "p1_50035_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 集束波动 (魔法2连全屏/高伤) · 节制10%团减+20%增疗", "[H2] P1 Dense Emptiness (Magical Raidwide/High, 2 hits) - Temperance")
            .UseCommand("mit.party.temperance")
            .RetryUntilWindowEnd()
            .Confirm("temperance", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1", "p1_50035_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 集束波动 (魔法2连全屏/高伤) · 全大赦10%减伤增疗", "[H2] P1 Dense Emptiness (Magical Raidwide/High, 2 hits) - Plenary Indulgence")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd()
            .Confirm("plenary-indulgence", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1", "p1_50049_2", TimelineAnchor.Impact, leadMs: 4000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 流星雨2 (魔法全屏/致命) · 礼仪之铃离体群抬", "[H2] P1 Meteorain 2 (Magical Raidwide/Lethal) - Liturgy of the Bell")
            .Run(TryCastLiturgy);
        plan.OnMechanic("p1", "p1_50007_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 强爆炸1 (魔法双T死刑/高伤) · 水流幕15%单减(MT)", "[H1] P1 Violent Burst 1 (Magical TB/High, 2 hits) - Aquaveil (MT)")
            .UseCommand("mit.ally.aquaveil", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1", "p1_50007_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 强爆炸2 (魔法双T死刑/高伤) · 神祝祷单盾(MT)", "[H1] P1 Violent Burst 2 (Magical TB/High, 2 hits) - Divine Benison (MT)")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1", "p1_50007_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 强爆炸1 (魔法双T死刑/高伤) · 水流幕15%单减(ST)", "[H2] P1 Violent Burst 1 (Magical TB/High, 2 hits) - Aquaveil (ST)")
            .UseCommand("mit.ally.aquaveil", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1", "p1_50007_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 强爆炸2 (魔法双T死刑/高伤) · 神祝祷单盾(ST)", "[H2] P1 Violent Burst 2 (Magical TB/High, 2 hits) - Divine Benison (ST)")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();
    }

    private static void TryCastLiturgy(in CombatFrame frame, ITimelineJobContext ctx)
    {
        ctx.InvokeCommand("mit.party.liturgy");
    }
}
