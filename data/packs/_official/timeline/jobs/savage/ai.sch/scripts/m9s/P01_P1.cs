using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M9S.Scholar;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 20000);

        plan.OnMechanic("p1", "p1_45956_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 魅亡之音 (魔法全屏/高伤) · 野战治疗阵10%群减与缓回", "[H2] P1 Killer Voice (Magical Raidwide/High) - Sacred Soil")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1", "p1_45955_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 粗暴之雨 (魔法多段/中伤) · 野战治疗阵10%群减与缓回", "[H2] P1 Brutal Rain (Magical MultiHit/Med, 3 hits) - Sacred Soil")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1", "p1_45926_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 施虐的尖啸 (魔法全屏/高伤) · 野战治疗阵10%群减与缓回", "[H1] P1 Sadistic Screech (Magical Raidwide/High) - Sacred Soil")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1", "p1_45956_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 魅亡之音 (魔法全屏/高伤) · 召唤炽天准备慰藉双群盾", "[H1] P1 Killer Voice (Magical Raidwide/High) - Summon Seraph")
            .UseCommand("mit.party.seraph")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1", "p1_45955_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 粗暴之雨 (魔法多段/中伤) · 疾风怒涛10%群减与疾跑", "[H1] P1 Brutal Rain (Magical MultiHit/Med, 3 hits) - Expedient")
            .UseCommand("mit.party.expedient")
            .RetryUntilWindowEnd()
            .Confirm("expedient", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1", "p1_45951_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 硬核之声 (魔法二连死刑/致命) · 豆子就绪时深谋远虑(MT)", "[H1] P1 Hardcore (Magical TB/Lethal, 2 hits) - Excogitation if Aetherflow ready (MT)")
            .Run(TryExcogitationMt);
        plan.OnMechanic("p1", "p1_45951_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 硬核之声 (魔法二连死刑/致命) · 豆子就绪时深谋远虑(ST)", "[H2] P1 Hardcore (Magical TB/Lethal, 2 hits) - Excogitation if Aetherflow ready (ST)")
            .Run(TryExcogitationSt);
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
