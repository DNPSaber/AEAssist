using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dmad.Dancer;

public sealed class P06_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5", "p5-end");

        plan.HoldBurstWindow("p5", 7974, 17605);
        plan.AllowBurstWindow("p5", 17605, 37605);
        plan.AllowBurstWindow("p5", 72470, 80470);

        plan.OnMechanic("p5_47892_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 双体开场致命AOE #1（交防守之桑巴）", "P5 _rsv_47892_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Raidwide / Lethal) - Shield Samba (party mitigation) [opener]")
            .UseCommand("mit.party.shield_samba")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5_47905_1", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .Note("P5 连续致命AOE（二连击后交治疗之华尔兹抬血）", "P5 _rsv_47905_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Raidwide / Lethal) - Curing Waltz (party heal)")
            .UseCommand("mit.party.curing_waltz")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5_49738_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 扑腾腾究极 #2（尾段致命AOE交防守之桑巴）", "P5 Ultima Upsurge (Magical Raidwide / Lethal) - Shield Samba (party mitigation) [finale]")
            .UseCommand("mit.party.shield_samba")
            .RetryUntilWindowEnd();
    }
}
