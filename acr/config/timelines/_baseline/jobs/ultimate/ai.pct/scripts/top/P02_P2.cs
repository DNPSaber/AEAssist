using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Pictomancer;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.HoldBurstWindow("p2", 0, 3384);
        plan.AllowBurstWindow("p2", 3384, 23384);
        plan.AllowBurstWindow("p2", 123384, 139313);

        plan.OnMechanic("p2_31538_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 欧米茄陨石流星（全团致命魔法连击，交昏乱）", "P2 Optimized Meteor (Magical Multi-Hit / Lethal) - Addle (party magic mitigation) [3 hits]")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd()
            .Confirm("addle", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_31524_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 宇宙记忆（转场致命AOE，交坦培拉扩散团盾）", "P2 Cosmo Memory (Magical Raidwide / Lethal) - Tempera Grassa (party shield) [intermission]")
            .UseCommand("mit.party.tempera_grassa")
            .RetryUntilWindowEnd();
    }
}
