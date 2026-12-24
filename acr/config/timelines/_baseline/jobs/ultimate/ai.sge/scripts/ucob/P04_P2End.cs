using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.Sage;

public sealed class P04_P2EndScript : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2-end");

        plan.OnMechanic("p2-end_9937_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2转场 第七灵灾（连续AOE起手交智慧之爱）", "P2 Seventh Umbral Era (Magical Raidwide / High) - Philosophia (party healing boost & HoT) [opener]")
            .UseCommand("mit.party.philosophia")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2-end_9939_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2转场 灵灾之焰（致命全屏AOE交坚角清汁）", "P2 Calamitous Blaze (Magical Raidwide / Lethal) - Kerachole (party 10% mitigation & regen) [intermission]")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2-end_9940_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P2转场 核爆吐息（落地致命死刑交白牛清汁）", "P2 Flare Breath (Magical Tankbuster / Lethal) - Taurochole (single-target heal & 10% mitigation) [post-retarget, tank swap]")
            .UseCommand("mit.ally.taurochole")
            .RetryUntilWindowEnd();
    }
}
