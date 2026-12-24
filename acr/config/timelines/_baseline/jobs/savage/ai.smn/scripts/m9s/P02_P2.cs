using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M9S.Summoner;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 60866, 78866);

        plan.OnMechanic("p2_45926_1", TimelineAnchor.Impact, leadMs: 18000, windowMs: 2000)
            .Note("施虐的尖啸 (全场AOE·魔法/高伤，2分爆发前预铺30s盾) - 守护之光", "P2 Sadistic Screech (Magical Raidwide / High) - Radiant Aegis (personal shield)")
            .UseCommand("mit.self.radiant_aegis")
            .RetryUntilWindowEnd();
    }
}
