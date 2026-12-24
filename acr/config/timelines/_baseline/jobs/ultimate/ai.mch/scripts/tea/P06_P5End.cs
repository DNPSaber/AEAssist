using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Tea.Machinist;

public sealed class P06_P5EndScript : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5-end");

        plan.HoldBurstWindow("p5-end", 6_670, 77_913);
        plan.AllowBurstWindow("p5-end", 77_913, 81_430);

        plan.OnMechanic("p5-end", "p5-end_18554_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 神圣审判（大审判转场致命AOE交策动）", "P5 Divine Judgment (Magical Raidwide / Lethal) - Tactician (party mitigation) [intermission]")
            .UseCommand("mit.party.tactician")
            .RetryUntilWindowEnd();
    }
}
