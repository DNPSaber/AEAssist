using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex74.Dancer;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.HoldBurstWindow("p3", 28344, 34163);
        plan.AllowBurstWindow("p3", 34163, 54163);
        plan.AllowBurstWindow("p3", 91778, 99778);
        plan.AllowBurstWindow("p3", 154163, 164075);

        plan.OnMechanic("p3_45680_1", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .Note("无控急行（全屏AOE/致死）· 治疗之华尔兹", "P3 Unlimited Express (Physical Raidwide / Lethal) - Curing Waltz (party heal)")
            .UseCommand("mit.party.curing_waltz")
            .RetryUntilWindowEnd()
            .Confirm("curing-waltz", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_45645_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("无尽狂奔（全屏AOE/致死）· 防守之桑巴", "P3 Runaway Train (Physical Raidwide / Lethal) - Shield Samba (party mitigation)")
            .UseCommand("mit.party.shield_samba")
            .RetryUntilWindowEnd()
            .Confirm("shield-samba", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_45699_1", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .Note("冲击波（全屏AOE/高伤）· 治疗之华尔兹", "P3 Shockwave (Magical Raidwide / High) - Curing Waltz (party heal)")
            .UseCommand("mit.party.curing_waltz")
            .RetryUntilWindowEnd()
            .Confirm("curing-waltz", timeoutMs: 4000, phaseBound: true);
    }
}
