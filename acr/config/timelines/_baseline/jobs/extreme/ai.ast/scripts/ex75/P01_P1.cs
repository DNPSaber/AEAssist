using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex75.Astrologian;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 4500, 24500);
        plan.AllowBurstWindow("p1", 124500, 144500);

        plan.OnMechanic("p1", "p1_49984_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 回归重波动 (魔法全屏/致命) · 命运之轮团减缓回", "[H1] P1 Great Return to Nothing (Magical Raidwide/Lethal) - Collective Unconscious")
            .UseCommand("mit.party.collective_unconscious")
            .RetryUntilWindowEnd()
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1", "p1_50042_1", TimelineAnchor.Impact, leadMs: 5000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 核心熔毁 (魔法8连分摊/高伤) · 中间学派盾疗增效", "[H1] P1 Meltdown (Magical MultiHit/High, 8 hits) - Neutral Sect")
            .UseCommand("mit.party.neutral_sect")
            .RetryUntilWindowEnd()
            .Confirm("neutral-sect", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1", "p1_50044_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 深度冻结 (魔法2连全屏/致命) · 命运之轮团减缓回", "[H1] P1 Deep Freeze (Magical Raidwide/Lethal, 2 hits) - Collective Unconscious")
            .UseCommand("mit.party.collective_unconscious")
            .RetryUntilWindowEnd()
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1", "p1_49984_1", TimelineAnchor.Impact, leadMs: 5000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 回归重波动 (魔法全屏/致命) · 中间学派盾疗增效", "[H2] P1 Great Return to Nothing (Magical Raidwide/Lethal) - Neutral Sect")
            .UseCommand("mit.party.neutral_sect")
            .RetryUntilWindowEnd()
            .Confirm("neutral-sect", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1", "p1_50042_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 核心熔毁 (魔法8连分摊/高伤) · 命运之轮团减缓回", "[H2] P1 Meltdown (Magical MultiHit/High, 8 hits) - Collective Unconscious")
            .UseCommand("mit.party.collective_unconscious")
            .RetryUntilWindowEnd()
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1", "p1_50035_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 集束波动 (魔法2连全屏/高伤) · 命运之轮团减缓回", "[H2] P1 Dense Emptiness (Magical Raidwide/High, 2 hits) - Collective Unconscious")
            .UseCommand("mit.party.collective_unconscious")
            .RetryUntilWindowEnd()
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1", "p1_50007_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 强爆炸1 (魔法双T死刑/高伤) · 耀星威光单减(MT)", "[H1] P1 Violent Burst 1 (Magical TB/High, 2 hits) - Exaltation (MT)")
            .UseCommand("mit.ally.exaltation", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd()
            .Confirm("exaltation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1", "p1_50007_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 强爆炸2 (魔法双T死刑/高伤) · 天星交错单盾(MT)", "[H1] P1 Violent Burst 2 (Magical TB/High, 2 hits) - Celestial Intersection (MT)")
            .UseCommand("mit.ally.celestial_intersection", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd()
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1", "p1_50007_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 强爆炸1 (魔法双T死刑/高伤) · 耀星威光单减(ST)", "[H2] P1 Violent Burst 1 (Magical TB/High, 2 hits) - Exaltation (ST)")
            .UseCommand("mit.ally.exaltation", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd()
            .Confirm("exaltation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1", "p1_50007_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 强爆炸2 (魔法双T死刑/高伤) · 天星交错单盾(ST)", "[H2] P1 Violent Burst 2 (Magical TB/High, 2 hits) - Celestial Intersection (ST)")
            .UseCommand("mit.ally.celestial_intersection", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd()
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);
    }
}
