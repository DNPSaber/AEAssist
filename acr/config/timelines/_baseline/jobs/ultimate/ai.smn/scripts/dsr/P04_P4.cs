using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Summoner;

public sealed class P04_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4", "p4-end", "p5");

        plan.HoldBurstWindow("p4", 0, 446);
        plan.AllowBurstWindow("p4", 446, 18446);
        plan.AllowBurstWindow("p4", 25371, 33371);

        plan.OnMechanic("p4_25369_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P4 光翼闪（高伤死刑交守护之光）", "P4 Brightwing (Magical Tankbuster / High) - Radiant Aegis (personal shield) [2 hits]")
            .UseCommand("mit.self.radiant_aegis")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p5_25316_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 纯洁心灵（转场致命AOE交昏乱）", "P4 Pure of Heart (Magical Raidwide / Lethal) - Addle (party magic mitigation) [intermission]")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd();
    }
}
