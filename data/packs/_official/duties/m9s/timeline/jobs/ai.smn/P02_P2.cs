using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M9S.Summoner;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 60866, 78866);

        plan.OnMechanic("p2", "p2_45926_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] 施虐的尖啸 (魔法全屏/高伤) · 守护之光个人护盾", "[D4] P2 Sadistic Screech (Magical Raidwide/High) - Radiant Aegis (AoE personal shield)")
            .UseCommand("mit.self.radiant_aegis")
            .RetryUntilWindowEnd();
    }
}
