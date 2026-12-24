using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.Paladin;

public sealed class P03_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 0, 4355);
        plan.AllowBurstWindow("p2", 49355, 57355);
        plan.AllowBurstWindow("p2", 109355, 124355);

        plan.OnMechanic("p2_9909_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 巴哈姆特之爪（物理五连死刑交圣盾阵）", "P2 Bahamut's Claw (Physical Tankbuster / High) - Holy Sheltron (personal mitigation) [tank swap, 5 hits]")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd()
            .Confirm("sheltron", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_9917_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 热离子光束（高伤全团分摊交雪仇）", "P2 Thermionic Beam (Magical Raidwide / High) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_9910_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 凶鸟尖喙（高伤物理死刑交圣盾阵）", "P2 Ravensbeak (Physical Tankbuster / High) - Holy Sheltron (personal mitigation) [tank swap]")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd()
            .Confirm("sheltron", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_9920_1", TimelineAnchor.Impact, leadMs: 1000, windowMs: 2000)
            .Note("P2 陨石流（连续点名覆盖后续伤害交雪仇）", "P2 Meteor Stream (Physical Multi-Hit / High) - Reprisal (party mitigation) [4 hits]")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_9921_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 月华冲（高伤物理死刑交圣盾阵）", "P2 Dalamud Dive (Physical Tankbuster / High) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd()
            .Confirm("sheltron", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_9917_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 热离子光束（高伤全团分摊开武装戍卫）", "P2 Thermionic Beam (Magical Raidwide / High) - Passage of Arms (party mitigation)")
            .UseCommand("mit.party.passage_of_arms")
            .RetryUntilWindowEnd()
            .Confirm("passage-of-arms", timeoutMs: 4000, phaseBound: true);
    }
}
