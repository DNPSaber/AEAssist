using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.Pictomancer;

public sealed class P03_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 0, 9355);
        plan.AllowBurstWindow("p2", 49355, 57355);
        plan.AllowBurstWindow("p2", 109355, 129355);

        plan.OnMechanic("p2_9917_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 热离子光束（全团魔法高伤，交昏乱）", "P2 Thermionic Beam (Magical Raidwide / High) - Addle (party magic mitigation)")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd()
            .Confirm("addle", timeoutMs: 4000, phaseBound: true);
    }
}
