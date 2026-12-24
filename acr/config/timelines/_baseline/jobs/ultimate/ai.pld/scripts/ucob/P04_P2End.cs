using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.Paladin;

public sealed class P04_P2EndScript : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2-end");

        plan.OnMechanic("p2-end_9939_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2-End 灵灾之焰（落地致命全屏AOE开神圣幕帘）", "P2-End Calamitous Blaze (Magical Raidwide / Lethal) - Divine Veil (party shield) [post-retarget]")
            .UseCommand("mit.party.divine_veil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2-end_9940_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2-End 核爆吐息（致命顺劈死刑开警戒）", "P2-End Flare Breath (Magical Tankbuster / Lethal) - Guardian (major personal mitigation) [tank swap]")
            .UseCommand("mit.self.sentinel")
            .RetryUntilWindowEnd()
            .Confirm("sentinel", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2-end_9940_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2-End 核爆吐息（致命顺劈死刑叠圣盾阵）", "P2-End Flare Breath (Magical Tankbuster / Lethal) - Holy Sheltron (personal mitigation) [tank swap]")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd()
            .Confirm("sheltron", timeoutMs: 4000, phaseBound: true);
    }
}
