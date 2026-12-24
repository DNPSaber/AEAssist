using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.Viper;

public sealed class P03_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 0, 9_355);
        plan.AllowBurstWindow("p2", 49_355, 57_355);
        plan.AllowBurstWindow("p2", 109_355, 129_355);

        plan.OnMechanic("p2_9910_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 奈尔·凶鸟尖喙（高伤物理死刑交牵制）", "P2 Ravensbeak (Physical Tankbuster / High) - Feint (party physical mitigation) [tank swap]")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
    }
}
