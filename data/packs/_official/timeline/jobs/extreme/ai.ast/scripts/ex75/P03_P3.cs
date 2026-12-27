using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex75.Astrologian;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 0, 12625);
        plan.AllowBurstWindow("p3", 112625, 132625);

        plan.OnMechanic("p3", "p3_49972_1", TimelineAnchor.Impact, leadMs: 5000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 至高无上1 (魔法全屏/高伤) · 中间学派盾疗增效", "[H1] P3 Almagest 1 (Magical Raidwide/High) - Neutral Sect")
            .UseCommand("mit.party.neutral_sect")
            .RetryUntilWindowEnd()
            .Confirm("neutral-sect", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_50046_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 暗影神圣 (魔法2连全屏/高伤) · 命运之轮团减缓回", "[H1] P3 Shrouded Holy (Magical Raidwide/High, 2 hits) - Collective Unconscious")
            .UseCommand("mit.party.collective_unconscious")
            .RetryUntilWindowEnd()
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_50006_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 爆炸2 (魔法4连/高伤) · 命运之轮团减缓回", "[H1] P3 Burst 2 (Magical MultiHit/High, 4 hits) - Collective Unconscious")
            .UseCommand("mit.party.collective_unconscious")
            .RetryUntilWindowEnd()
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_50006_2", TimelineAnchor.Impact, leadMs: 5000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 爆炸2 (魔法4连/高伤) · 中间学派盾疗增效", "[H1] P3 Burst 2 (Magical MultiHit/High, 4 hits) - Neutral Sect")
            .UseCommand("mit.party.neutral_sect")
            .RetryUntilWindowEnd()
            .Confirm("neutral-sect", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_49972_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 至高无上1 (魔法全屏/高伤) · 命运之轮团减缓回", "[H2] P3 Almagest 1 (Magical Raidwide/High) - Collective Unconscious")
            .UseCommand("mit.party.collective_unconscious")
            .RetryUntilWindowEnd()
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_49984_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 回归重波动 (魔法全屏/致命) · 命运之轮团减缓回", "[H2] P3 Great Return to Nothing (Magical Raidwide/Lethal) - Collective Unconscious")
            .UseCommand("mit.party.collective_unconscious")
            .RetryUntilWindowEnd()
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_49984_1", TimelineAnchor.Impact, leadMs: 5000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 回归重波动 (魔法全屏/致命) · 中间学派盾疗增效", "[H2] P3 Great Return to Nothing (Magical Raidwide/Lethal) - Neutral Sect")
            .UseCommand("mit.party.neutral_sect")
            .RetryUntilWindowEnd()
            .Confirm("neutral-sect", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_50006_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 爆炸2 (魔法4连/高伤) · 命运之轮团减缓回", "[H2] P3 Burst 2 (Magical MultiHit/High, 4 hits) - Collective Unconscious")
            .UseCommand("mit.party.collective_unconscious")
            .RetryUntilWindowEnd()
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_50007_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 强爆炸1 (魔法双T死刑/中伤) · 耀星威光单减(MT)", "[H1] P3 Violent Burst 1 (Magical TB/Med, 2 hits) - Exaltation (MT)")
            .UseCommand("mit.ally.exaltation", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd()
            .Confirm("exaltation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_50007_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 强爆炸2 (魔法双T死刑/中伤) · 天星交错单盾(MT)", "[H1] P3 Violent Burst 2 (Magical TB/Med, 2 hits) - Celestial Intersection (MT)")
            .UseCommand("mit.ally.celestial_intersection", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd()
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_50007_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 强爆炸1 (魔法双T死刑/中伤) · 耀星威光单减(ST)", "[H2] P3 Violent Burst 1 (Magical TB/Med, 2 hits) - Exaltation (ST)")
            .UseCommand("mit.ally.exaltation", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd()
            .Confirm("exaltation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_50007_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 强爆炸2 (魔法双T死刑/中伤) · 天星交错单盾(ST)", "[H2] P3 Violent Burst 2 (Magical TB/Med, 2 hits) - Celestial Intersection (ST)")
            .UseCommand("mit.ally.celestial_intersection", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd()
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);
    }
}
