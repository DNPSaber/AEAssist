using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.Sage;

public sealed class P03_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 0, 9355);
        plan.AllowBurstWindow("p2", 109355, 129355);

        plan.OnMechanic("p2_9917_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 热离子光束（高伤分摊交坚角清汁）", "P2 Thermionic Beam (Magical Raidwide / High) - Kerachole (party 10% mitigation & regen)")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2_9927_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P2 雷光链（单人死刑交白牛清汁）", "P2 Chain Lightning (Magical Tankbuster / Low) - Taurochole (single-target heal & 10% mitigation)")
            .UseCommand("mit.ally.taurochole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2_9910_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P2 凶鸟尖喙（高伤死刑交白牛清汁）", "P2 Ravensbeak (Physical Tankbuster / High) - Taurochole (single-target heal & 10% mitigation) [tank swap]")
            .UseCommand("mit.ally.taurochole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2_9920_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 陨石流（慢轴连击高伤交泛输血）", "P2 Meteor Stream (Physical Multi-Hit / High) - Panhaima (party multi-stack shield) [4 hits]")
            .UseCommand("mit.party.panhaima")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2_9917_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 热离子光束（慢轴高伤分摊交整体论）", "P2 Thermionic Beam (Magical Raidwide / High) - Holos (party heal, shield & 10% mitigation)")
            .UseCommand("mit.party.holos")
            .RetryUntilWindowEnd();
    }
}
