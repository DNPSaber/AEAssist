using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Gunbreaker;

public sealed class P04_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3", "p3-end");

        plan.AllowBurstWindow("p3", 41_977, 49_977);
        plan.AllowBurstWindow("p3", 104_071, 119_071);

        plan.OnMechanic("p3_31573_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 你好，世界（Magical/Raidwide/Lethal） · 光之心 · 错峰90s团减", "[MT] P3 Hello, World (Magical Raidwide / Lethal) - Heart of Light - staggered 90s party mit")
            .UseCommand("mit.party.heart_of_light")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-light", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_31574_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 严重错误：同步（Magical/Raidwide/High） · 雪仇 · 错峰雪仇", "[MT] P3 Critical Synchronization Bug (Magical Raidwide / High) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_31574_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 严重错误：同步（Magical/Raidwide/Medium） · 雪仇 · 错峰雪仇", "[ST] P3 Critical Synchronization Bug (Magical Raidwide / Medium) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_31574_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 严重错误：同步（Magical/Raidwide/Medium） · 光之心 · 错峰90s团减", "[ST] P3 Critical Synchronization Bug (Magical Raidwide / Medium) - Heart of Light - staggered 90s party mit")
            .UseCommand("mit.party.heart_of_light")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-light", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_31588_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 严重错误（Magical/Raidwide/Lethal） · 雪仇 · 错峰雪仇", "[MT] P3 Critical Error (Magical Raidwide / Lethal) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_31588_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 严重错误（Magical/Raidwide/Lethal） · 光之心 · 错峰90s团减", "[MT] P3 Critical Error (Magical Raidwide / Lethal) - Heart of Light - staggered 90s party mit")
            .UseCommand("mit.party.heart_of_light")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-light", timeoutMs: 4000, phaseBound: true);
    }
}
