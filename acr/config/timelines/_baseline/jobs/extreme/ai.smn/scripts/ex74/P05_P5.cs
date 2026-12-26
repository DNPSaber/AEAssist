using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex74.Summoner;

public sealed class P05_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 16718, 34718);
        plan.AllowBurstWindow("p5", 74333, 82333);
        plan.AllowBurstWindow("p5", 136718, 154718);

        plan.OnMechanic("p5", "p5_45669_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] P5 掉落 (物理2连全屏/高伤) · 守护之光AoE护盾", "[D4] P5 Plummet (Physical Raidwide/High, 2 hits) - Radiant Aegis (AoE)")
            .UseCommand("mit.self.radiant_aegis")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5", "p5_45669_4", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] P5 掉落 (物理多段/轻伤) · 守护之光AoE护盾", "[D4] P5 Plummet (Physical MultiHit/Low) - Radiant Aegis (AoE)")
            .UseCommand("mit.self.radiant_aegis")
            .RetryUntilWindowEnd();
    }
}
