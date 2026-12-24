using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Pictomancer;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1", "wind-end");

        plan.AllowBurstWindow("p1", 5000, 25000);
        plan.HoldBurstWindow("p1", 125000, 132344);
        plan.HoldBurstWindow("wind-end", 0, 6331);

        plan.OnMechanic("p1_11074_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 寒风之歌（全团致命魔法AOE，交昏乱）", "P1 Mistral Song (Magical Raidwide / Lethal) - Addle (party magic mitigation)")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_11093_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 大气爆发（转场致命AOE，交坦培拉扩散团盾）", "P1 Aerial Blast (Magical Raidwide / Lethal) - Tempera Grassa (party shield) [intermission]")
            .UseCommand("mit.party.tempera_grassa")
            .RetryUntilWindowEnd();
    }
}
