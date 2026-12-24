using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.Paladin;

public sealed class P02_P1EndScript : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1-end");


        plan.OnMechanic("p1-end_9912_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1-End 天崩地裂（转场致命AOE开武装戍卫）", "P1-End Heavensfall (Magical Raidwide / High) - Passage of Arms (party mitigation) [intermission]")
            .UseCommand("mit.party.passage_of_arms")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1-end_9921_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1-End 月华冲（高伤物理死刑交圣盾阵）", "P1-End Dalamud Dive (Physical Tankbuster / High) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1-end_9909_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1-End 巴哈姆特之爪（物理连击死刑开壁垒）", "P1-End Bahamut's Claw (Physical Tankbuster / High) - Bulwark (guaranteed block) [tank swap, 5 hits]")
            .UseCommand("mit.self.bulwark")
            .RetryUntilWindowEnd();
    }
}
