using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Fru.Summoner;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3", "p3-end");

        plan.AllowBurstWindow("p3", 53172, 71172);
        plan.AllowBurstWindow("p3", 105432, 113432);

        plan.OnMechanic("p3_40266_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P3 时间压缩·绝（开场致命AOE交守护之光）", "P3 Ultimate Relativity (Magical Raidwide / Lethal) - Radiant Aegis (personal shield) [opener]")
            .UseCommand("mit.self.radiant_aegis")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3_40282_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P3 脉冲星震波（一运后致命AOE交守护之光）", "P3 Shockwave Pulsar (Magical Raidwide / Lethal) - Radiant Aegis (personal shield)")
            .UseCommand("mit.self.radiant_aegis")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3_40282_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 脉冲星震波（二运后致命AOE交昏乱）", "P3 Shockwave Pulsar (Magical Raidwide / Lethal) - Addle (party magic mitigation)")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3_40335_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P3 记忆终结（软狂暴转场致命AOE交守护之光）", "P3 Memory's End (Magical Raidwide / Lethal) - Radiant Aegis (personal shield) [intermission]")
            .UseCommand("mit.self.radiant_aegis")
            .RetryUntilWindowEnd();
    }
}
