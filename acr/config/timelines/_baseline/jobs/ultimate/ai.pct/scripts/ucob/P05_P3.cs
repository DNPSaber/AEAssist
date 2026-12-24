using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.Pictomancer;

public sealed class P05_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 32347, 40347);
        plan.HoldBurstWindow("p3", 92347, 112517);
        plan.AllowBurstWindow("p3", 121991, 132517);
        plan.AllowBurstWindow("p3", 212347, 218923);
        plan.AllowBurstWindow("p3", 238260, 245585);

        plan.OnMechanic("p3_9942_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 黑炎后十亿核爆（全团致命AOE，交坦培拉扩散团盾）", "P3 Gigaflare (Magical Raidwide / Lethal) - Tempera Grassa (party shield)")
            .UseCommand("mit.party.tempera_grassa")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3_9942_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 冲锋后十亿核爆（全团致命魔法AOE，交昏乱）", "P3 Gigaflare (Magical Raidwide / Lethal) - Addle (party magic mitigation) [2 hits]")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd();
    }
}
