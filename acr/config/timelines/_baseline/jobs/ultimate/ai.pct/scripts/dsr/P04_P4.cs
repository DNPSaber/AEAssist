using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Pictomancer;

public sealed class P04_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4", "p4-end", "p5");

        plan.HoldBurstWindow("p4", 0, 446);
        plan.AllowBurstWindow("p4", 446, 20446);
        plan.AllowBurstWindow("p4", 25371, 33371);

        plan.OnMechanic("p5_25316_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 纯洁心灵（救出圣女转场致命魔法AOE，交昏乱）", "P4 Pure of Heart (Magical Raidwide / Lethal) - Addle (party magic mitigation) [intermission]")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd();
    }
}
