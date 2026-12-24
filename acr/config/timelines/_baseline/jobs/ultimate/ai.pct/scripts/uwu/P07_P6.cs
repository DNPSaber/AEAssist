using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Pictomancer;

public sealed class P07_P6Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p6");

        plan.AllowBurstWindow("p6", 0, 3212);
        plan.AllowBurstWindow("p6", 50029, 57928);

        plan.OnMechanic("p6_11137_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 二运 以太炸弹（全团高伤AOE，交坦培拉扩散团盾，CD可转回P8）", "P6 Aetheroplasm (Magical Raidwide / High) - Tempera Grassa (party shield)")
            .UseCommand("mit.party.tempera_grassa")
            .RetryUntilWindowEnd();
    }
}
