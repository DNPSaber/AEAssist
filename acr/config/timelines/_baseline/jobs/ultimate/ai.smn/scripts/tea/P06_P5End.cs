using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Tea.Summoner;

public sealed class P06_P5EndScript : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5-end");

        plan.HoldBurstWindow("p5-end", 6670, 77913);
        plan.AllowBurstWindow("p5-end", 77913, 81430);

        plan.OnMechanic("p5-end_18554_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P5 神圣审判（合体转场致命AOE交守护之光）", "P5 Divine Judgment (Magical Raidwide / Lethal) - Radiant Aegis (personal shield) [intermission]")
            .UseCommand("mit.self.radiant_aegis")
            .RetryUntilWindowEnd();
    }
}
