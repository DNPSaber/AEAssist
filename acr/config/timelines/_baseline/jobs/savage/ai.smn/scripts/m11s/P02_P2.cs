using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M11S.Summoner;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 48497, 66497);
        plan.AllowBurstWindow("p2", 108497, 116497);

        plan.OnMechanic("p2_46086_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("天顶的主宰 (全场AOE·物理/致命) - 守护之光", "P2 Crown of Arcadia (Physical Raidwide / Lethal) - Radiant Aegis (personal shield)")
            .UseCommand("mit.self.radiant_aegis")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2_46116_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("霸王飓风 (多段AOE·魔法/高伤) - 昏乱", "P2 Eye of the Hurricane (Magical Multi-Hit / High) - Addle (party magic mitigation) [4 hits]")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd()
            .Confirm("addle", timeoutMs: 4000, phaseBound: true);
    }
}
