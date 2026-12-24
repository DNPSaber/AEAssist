using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dmad.Machinist;

public sealed class P03_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 46_417, 61_417);
        plan.AllowBurstWindow("p2", 166_417, 168_746);

        plan.OnMechanic("p2", "p2_47804_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 遗弃末世（双腕阶段致命全屏AOE交策动）", "P2 Forsaken (Magical Raidwide / Lethal) - Tactician (party mitigation)")
            .UseCommand("mit.party.tactician")
            .RetryUntilWindowEnd()
            .Confirm("tactician", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2", "p2_47805_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 制裁之光（双腕末段致命全屏AOE交策动）", "P2 Light of Judgment (Magical Raidwide / Lethal) - Tactician (party mitigation)")
            .UseCommand("mit.party.tactician")
            .RetryUntilWindowEnd()
            .Confirm("tactician", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2", "p2_47823_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 破坏之翼（转场前高伤死刑交武装解除）", "P2 Wings of Destruction (Magical Tankbuster / Lethal) - Dismantle (party mitigation) [pre-intermission, 2 hits]")
            .UseCommand("mit.party.dismantle")
            .RetryUntilWindowEnd()
            .Confirm("dismantle", timeoutMs: 4000, phaseBound: true);
    }
}
