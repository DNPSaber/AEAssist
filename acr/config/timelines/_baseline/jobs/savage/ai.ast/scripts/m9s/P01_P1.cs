using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M9S.Astrologian;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 4500, 24500);

        plan.OnMechanic("p1", "p1_45956_1", TimelineAnchor.Impact, leadMs: 5000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 魅亡之音 (魔法全屏/高伤) · 中间学派群盾与增疗", "[H1] P1 Killer Voice (Magical Raidwide/High) - Neutral Sect")
            .UseCommand("mit.party.neutral_sect")
            .RetryUntilWindowEnd()
            .Confirm("neutral-sect", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1", "p1_45926_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 施虐的尖啸 (魔法全屏/高伤) · 命运之轮群减与缓回", "[H1] P1 Sadistic Screech (Magical Raidwide/High) - Collective Unconscious")
            .UseCommand("mit.party.collective_unconscious")
            .RetryUntilWindowEnd()
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1", "p1_45955_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 粗暴之雨 (魔法多段/中伤) · 中间学派群盾与增疗", "[H2] P1 Brutal Rain (Magical MultiHit/Med, 3 hits) - Neutral Sect")
            .UseCommand("mit.party.neutral_sect")
            .RetryUntilWindowEnd()
            .Confirm("neutral-sect", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1", "p1_45942_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 共振波 (魔法多段/中伤) · 命运之轮群减与缓回", "[H2] P1 Blast Beat (Magical MultiHit/Med, 12 hits) - Collective Unconscious")
            .UseCommand("mit.party.collective_unconscious")
            .RetryUntilWindowEnd()
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1", "p1_45951_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 硬核之声 (魔法二连死刑/致命) · 擢升单体减伤(MT)", "[H1] P1 Hardcore (Magical TB/Lethal, 2 hits) - Exaltation (MT)")
            .UseCommand("mit.ally.exaltation", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd()
            .Confirm("exaltation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1", "p1_45951_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 硬核之声 (魔法二连死刑/致命) · 擢升单体减伤(ST)", "[H2] P1 Hardcore (Magical TB/Lethal, 2 hits) - Exaltation (ST)")
            .UseCommand("mit.ally.exaltation", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd()
            .Confirm("exaltation", timeoutMs: 4000, phaseBound: true);
    }
}
