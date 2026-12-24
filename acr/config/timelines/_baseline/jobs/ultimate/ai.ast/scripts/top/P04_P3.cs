using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Astrologian;

public sealed class P04_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3", "p3-end");

        plan.AllowBurstWindow("p3", 0, 4071);
        plan.AllowBurstWindow("p3", 104071, 124071);

        plan.OnMechanic("p3_31573_1", TimelineAnchor.Impact, leadMs: 4994, windowMs: 2000)
            .Note("P3 你好，世界（开场全屏致命AOE交中间学派）", "P3 Hello, World (Magical Raidwide / Lethal) - Neutral Sect (party shield & healing boost) [opener]")
            .UseCommand("mit.party.neutral_sect")
            .RetryUntilWindowEnd()
            .Confirm("neutral-sect", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_31575_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 严重错误：上溢（第二轮连线分摊AOE交命运之轮）", "P3 Critical Overflow Bug (Magical Raidwide / Medium) - Collective Unconscious (party mitigation & regen) [2 hits]")
            .UseCommand("mit.party.collective_unconscious")
            .RetryUntilWindowEnd()
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_31588_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 严重错误（小电视前全屏致命AOE交命运之轮）", "P3 Critical Error (Magical Raidwide / Lethal) - Collective Unconscious (party mitigation & regen)")
            .UseCommand("mit.party.collective_unconscious")
            .RetryUntilWindowEnd()
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);
    }
}
