using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.Scholar;

public sealed class P02_P1EndScript : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1-end");


        plan.OnMechanic("p1-end", "p1-end_9912_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1转P2 天崩地裂（上天AOE交异想的幻光）", "P1 Heavensfall (Magical Raidwide / High) - Fey Illumination (party magic mitigation & heal boost)")
            .UseCommand("mit.party.fey_illumination")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1-end", "p1-end_9920_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1转P2 陨石流（连击开疾风怒涛之计减伤+加速）", "P1 Meteor Stream (Physical Multi-Hit / High) - Expedient (party mitigation & sprint) [4 hits]")
            .UseCommand("mit.party.expedient")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1-end", "p1-end_9921_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1转P2 月华冲（分摊/死刑交生命回生法）", "P1 Dalamud Dive (Physical Tankbuster / High) - Protraction (max HP & healing boost)")
            .UseCommand("mit.ally.protraction")
            .RetryUntilWindowEnd();
    }
}
