using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.Machinist;

public sealed class P07_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 90_776, 105_776);
        plan.AllowBurstWindow("p5", 210_776, 225_776);

        plan.OnMechanic("p5_9964_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 无尽顿悟 #1（金巴哈开场致命AOE交策动）", "P5 Morn Afah (Magical Raidwide / Lethal) - Tactician (party mitigation) [opener]")
            .UseCommand("mit.party.tactician")
            .RetryUntilWindowEnd()
            .Confirm("tactician", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_9962_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 死亡轮回 #1（金巴哈首轮死刑交武装解除）", "P5 Akh Morn (Magical Tankbuster / Lethal) - Dismantle (party mitigation)")
            .UseCommand("mit.party.dismantle")
            .RetryUntilWindowEnd()
            .Confirm("dismantle", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_9964_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 无尽顿悟 #4（末段致命AOE交策动）", "P5 Morn Afah (Magical Raidwide / Lethal) - Tactician (party mitigation)")
            .UseCommand("mit.party.tactician")
            .RetryUntilWindowEnd()
            .Confirm("tactician", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_9963_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 死亡轮回 #4（末段死刑补交武装解除）", "P5 Akh Morn (Magical Tankbuster / Medium) - Dismantle (party mitigation) [3 hits]")
            .UseCommand("mit.party.dismantle")
            .RetryUntilWindowEnd()
            .Confirm("dismantle", timeoutMs: 4000, phaseBound: true);
    }
}
