using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.Warrior;

public sealed class P03_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 0, 4355);
        plan.AllowBurstWindow("p2", 49355, 57355);
        plan.AllowBurstWindow("p2", 109355, 124355);

        plan.OnMechanic("p2_9909_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2 巴哈姆特之爪（五连死刑开原初的直觉）", "P2 Bahamut's Claw (Physical Tankbuster / High) - Bloodwhetting (personal mitigation & heal) [tank swap, 5 hits]")
            .UseCommand("mit.self.bloodwhetting")
            .RetryUntilWindowEnd()
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_9917_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 热离子光束（全团分摊交雪仇）", "P2 Thermionic Beam (Magical Raidwide / High) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_9909_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2 巴哈姆特之爪（二轮五连开原初的直觉）", "P2 Bahamut's Claw (Physical Tankbuster / Low) - Bloodwhetting (personal mitigation & heal) [5 hits]")
            .UseCommand("mit.self.bloodwhetting")
            .RetryUntilWindowEnd()
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_9910_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2 凶鸟尖喙（高伤换T死刑开原初的直觉）", "P2 Ravensbeak (Physical Tankbuster / High) - Bloodwhetting (personal mitigation & heal) [tank swap]")
            .UseCommand("mit.self.bloodwhetting")
            .RetryUntilWindowEnd()
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_9920_1", TimelineAnchor.Impact, leadMs: 1000, windowMs: 2000)
            .Note("P2 陨石流（连发点名AOE交雪仇）", "P2 Meteor Stream (Physical Multi-Hit / High) - Reprisal (party mitigation) [4 hits]")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_9921_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 月华冲（高伤顺劈死刑开复仇）", "P2 Dalamud Dive (Physical Tankbuster / High) - Damnation (major personal mitigation)")
            .UseCommand("mit.self.vengeance")
            .RetryUntilWindowEnd()
            .Confirm("vengeance", timeoutMs: 4000, phaseBound: true);
    }
}
