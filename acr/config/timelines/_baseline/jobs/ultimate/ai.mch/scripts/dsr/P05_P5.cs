using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Machinist;

public sealed class P05_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 82_362, 92_170);

        plan.OnMechanic("p5", "p5_25543_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 天踵（风枪后高伤死刑交武装解除）", "P5 Heavenly Heel (Physical Tankbuster / Lethal) - Dismantle (party mitigation) [tank swap]")
            .UseCommand("mit.party.dismantle")
            .RetryUntilWindowEnd()
            .Confirm("dismantle", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5", "p5_25542_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 古代爆震 #2（死刻后致命全屏AOE交策动）", "P5 Ancient Quaga (Magical Raidwide / Lethal) - Tactician (party mitigation)")
            .UseCommand("mit.party.tactician")
            .RetryUntilWindowEnd()
            .Confirm("tactician", timeoutMs: 4000, phaseBound: true);
    }
}
