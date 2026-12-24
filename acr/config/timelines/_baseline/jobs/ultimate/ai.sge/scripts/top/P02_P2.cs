using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Sage;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.HoldBurstWindow("p2", 0, 3384);
        plan.AllowBurstWindow("p2", 3384, 23384);
        plan.AllowBurstWindow("p2", 123384, 139313);

        plan.OnMechanic("p2_31538_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 欧米茄陨石流星（二运分摊连击致命AOE交坚角清汁）", "P2 Optimized Meteor (Magical Multi-Hit / Lethal) - Kerachole (party 10% mitigation & regen) [3 hits]")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2_31524_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 宇宙记忆（转P3致命AOE交泛输血）", "P2 Cosmo Memory (Magical Raidwide / Lethal) - Panhaima (party multi-stack shield)")
            .UseCommand("mit.party.panhaima")
            .RetryUntilWindowEnd()
            .Confirm("panhaima", timeoutMs: 4000, phaseBound: true);
    }
}
