using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Pictomancer;

public sealed class P05_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 22555, 30555);

        plan.OnMechanic("p4_31615_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 波动炮#2（全团高伤AOE，交坦培拉扩散团盾）", "P4 Wave Cannon (Magical Raidwide / High) - Tempera Grassa (party shield) [2 hits]")
            .UseCommand("mit.party.tempera_grassa")
            .RetryUntilWindowEnd();
    }
}
