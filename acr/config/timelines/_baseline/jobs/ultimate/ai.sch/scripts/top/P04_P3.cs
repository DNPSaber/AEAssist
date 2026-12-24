using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Scholar;

public sealed class P04_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3", "p3-end");

        plan.OnMechanic("p3", "p3_31573_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 你好世界（开场致命AOE召唤炽天铺慰藉盾）", "P3 Hello, World (Magical Raidwide / Lethal) - Summon Seraph (party Consolation shields) [opener]")
            .UseCommand("mit.party.seraph")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3", "p3_31575_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 严重错误2轮（连续分摊AOE交野战治疗阵）", "P3 Critical Overflow Bug (Magical Raidwide / Medium) - Sacred Soil (party 10% mitigation & regen) [2 hits]")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3", "p3_31574_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 严重错误3轮（开炽天附体全队HoT+瞬发盾）", "P3 Critical Synchronization Bug (Magical Raidwide / Medium) - Seraphism (party instant shields & HoT) [2 hits]")
            .UseCommand("mit.party.seraphism")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3", "p3_31574_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 严重错误4轮（跑位传递开疾风怒涛之计）", "P3 Critical Synchronization Bug (Magical Raidwide / Medium) - Expedient (party mitigation & sprint) [2 hits]")
            .UseCommand("mit.party.expedient")
            .RetryUntilWindowEnd()
            .Confirm("expedient", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_31588_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 严重错误（大AOE收尾交野战治疗阵）", "P3 Critical Error (Magical Raidwide / Lethal) - Sacred Soil (party 10% mitigation & regen) [finale]")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();

        plan.AllowBurstWindow("p3", 104071, 119071);
    }
}
