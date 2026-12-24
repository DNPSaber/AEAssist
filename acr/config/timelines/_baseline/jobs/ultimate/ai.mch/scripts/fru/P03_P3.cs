using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Fru.Machinist;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3", "p3-end");

        plan.AllowBurstWindow("p3", 53_172, 68_172);

        plan.OnMechanic("p3", "p3_40276_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 黑暗爆炎 #1（时间压缩·绝内高伤机制交武装解除）", "P3 Dark Fire III (Magical Tankbuster / Lethal) - Dismantle (party mitigation) [2 hits]")
            .UseCommand("mit.party.dismantle")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3", "p3_40282_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 脉冲星震波 #2（地火后致命全屏AOE交策动）", "P3 Shockwave Pulsar (Magical Raidwide / Lethal) - Tactician (party mitigation)")
            .UseCommand("mit.party.tactician")
            .RetryUntilWindowEnd()
            .Confirm("tactician", timeoutMs: 4000, phaseBound: true);
    }
}
