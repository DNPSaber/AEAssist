using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.WhiteMage;

public sealed class P04_P2EndScript : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2-end");

        plan.OnMechanic("p2-end_9939_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 退场灵灾之焰（三连转场致命AOE交节制）", "P2 Calamitous Blaze (Magical Raidwide / Lethal) - Temperance (party mitigation & healing boost) [intermission]")
            .UseCommand("mit.party.temperance")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2-end_9940_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P2 退场核爆吐息（致命死刑交水流幕）", "P2 Flare Breath (Magical Tankbuster / Lethal) - Aquaveil (single-target mitigation) [tank swap]")
            .UseCommand("mit.ally.aquaveil")
            .RetryUntilWindowEnd();
    }
}
