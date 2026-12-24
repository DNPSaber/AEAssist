using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.Gunbreaker;

public sealed class P04_P2EndScript : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2-end");

        plan.OnMechanic("p2-end", "p2-end_9939_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2退场 灵灾之焰（转场致命魔法AOE交光之心）", "P2 Calamitous Blaze (Magical Raidwide / Lethal) - Heart of Light (party magic mitigation) [intermission]")
            .UseCommand("mit.party.heart_of_light")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2-end", "p2-end_9940_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P2退场 核爆吐息（魔法死刑交极光抬血）", "P2 Flare Breath (Magical Tankbuster / Lethal) - Aurora (regen) [tank swap]")
            .UseCommand("mit.self.aurora")
            .RetryUntilWindowEnd()
            .Confirm("aurora", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2-end", "p2-end_9940_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2退场 核爆吐息（魔法死刑叠石之心）", "P2 Flare Breath (Magical Tankbuster / Lethal) - Heart of Corundum (personal mitigation) [tank swap]")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);
    }
}
