using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.Astrologian;

public sealed class P04_P2EndScript : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2-end");

        plan.OnMechanic("p2-end_9939_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 退场·灵灾之焰（巴哈降临致命AOE交命运之轮）", "P2 Calamitous Blaze (Magical Raidwide / Lethal) - Collective Unconscious (party mitigation & regen)")
            .UseCommand("mit.party.collective_unconscious")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2-end_9940_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P2 退场·核爆吐息（转场后死刑吐息交擢升）", "P2 Flare Breath (Magical Tankbuster / Lethal) - Exaltation (single-target mitigation) [post-retarget, tank swap]")
            .UseCommand("mit.ally.exaltation")
            .RetryUntilWindowEnd()
            .Confirm("exaltation", timeoutMs: 4000, phaseBound: true);
    }
}
