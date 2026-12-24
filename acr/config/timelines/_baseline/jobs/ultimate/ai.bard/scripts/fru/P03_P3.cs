using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Fru.Bard;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3", "p3-end");

        plan.AllowBurstWindow("p3", 53_172, 73_172);

        plan.OnMechanic("p3_40277_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 黑暗神圣 #3（时间压缩尾段致命AOE交大地神增疗）", "P3 Unholy Darkness (Magical Raidwide / Lethal) - Nature's Minne (party healing boost) [finale]")
            .UseCommand("mit.party.natures_minne")
            .RetryUntilWindowEnd()
            .Confirm("natures-minne", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_40282_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 脉冲星震波 #2（地火后致命AOE交行吟）", "P3 Shockwave Pulsar (Magical Raidwide / Lethal) - Troubadour (party mitigation)")
            .UseCommand("mit.party.troubadour")
            .RetryUntilWindowEnd()
            .Confirm("troubadour", timeoutMs: 4000, phaseBound: true);
    }
}
