using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Fru.Dancer;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3", "p3-end");

        plan.AllowBurstWindow("p3", 53172, 73172);
        plan.AllowBurstWindow("p3", 105432, 113432);

        plan.OnMechanic("p3_40282_1", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .Note("P3 脉冲星震波 #1（水波分摊后致命AOE交治疗之华尔兹抬血）", "P3 Shockwave Pulsar (Magical Raidwide / Lethal) - Curing Waltz (party heal)")
            .UseCommand("mit.party.curing_waltz")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_40282_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 脉冲星震波 #2（二运致命AOE交防守之桑巴）", "P3 Shockwave Pulsar (Magical Raidwide / Lethal) - Shield Samba (party mitigation)")
            .UseCommand("mit.party.shield_samba")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_40335_1", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .Note("P3 记忆终结（狂暴读条致命AOE交治疗之华尔兹抬血）", "P3 Memory's End (Magical Raidwide / Lethal) - Curing Waltz (party heal)")
            .UseCommand("mit.party.curing_waltz")
            .RetryUntilWindowEnd();
    }
}
