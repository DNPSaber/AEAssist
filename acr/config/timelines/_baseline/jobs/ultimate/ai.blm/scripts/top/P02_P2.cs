using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.BlackMage;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.HoldBurstWindow("p2", 0, 3384);
        plan.AllowBurstWindow("p2", 3384, 23384);
        plan.AllowBurstWindow("p2", 123384, 139313);

        plan.OnMechanic("p2_31538_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 欧米茄陨石流星（群体多段魔法AOE交昏乱）", "P2 Optimized Meteor (Magical Multi-Hit / Lethal) - Addle (party magic mitigation) [3 hits]")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2_31524_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 宇宙记忆（转场致命AOE开魔罩自保）", "P2 Cosmo Memory (Magical Raidwide / Lethal) - Manaward (personal shield) [intermission]")
            .UseCommand("mit.self.manaward")
            .RetryUntilWindowEnd();
    }
}
