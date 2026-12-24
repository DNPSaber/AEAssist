using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.WhiteMage;

public sealed class P04_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3", "p3-end");

        plan.AllowBurstWindow("p3", 104071, 119071);

        plan.OnMechanic("p3_31573_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P3 你好世界（转场致命AOE交全大赦）", "P3 Hello, World (Magical Raidwide / Lethal) - Plenary Indulgence (party AoE heal boost) [intermission]")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_31574_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P3 第三轮严重错误同步（分摊炸线交全大赦）", "P3 Critical Synchronization Bug (Magical Raidwide / Medium) - Plenary Indulgence (party AoE heal boost) [2 hits]")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_31588_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 严重错误收尾（致命全屏AOE交节制）", "P3 Critical Error (Magical Raidwide / Lethal) - Temperance (party mitigation & healing boost) [finale]")
            .UseCommand("mit.party.temperance")
            .RetryUntilWindowEnd()
            .Confirm("temperance", timeoutMs: 4000, phaseBound: true);
    }
}
