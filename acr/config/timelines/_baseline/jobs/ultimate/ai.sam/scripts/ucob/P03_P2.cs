using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.Samurai;

public sealed class P03_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 0, 4_355);
        plan.AllowBurstWindow("p2", 49_355, 57_355);
        plan.AllowBurstWindow("p2", 109_355, 124_355);

        plan.OnMechanic("p2_9917_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2 热离子光束（高伤全团AOE交天眼通）", "P2 Thermionic Beam (Magical Raidwide / High) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .RetryUntilWindowEnd()
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_9909_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 巴哈姆特之爪2（物理连击死刑交牵制）", "P2 Bahamut's Claw (Physical Tankbuster / Low) - Feint (party physical mitigation) [5 hits]")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_9910_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2 凶鸟尖喙（高伤死刑交天眼通）", "P2 Ravensbeak (Physical Tankbuster / High) - Tengentsu (personal mitigation) [tank swap]")
            .UseCommand("mit.self.tengentsu")
            .RetryUntilWindowEnd()
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
    }
}
