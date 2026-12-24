using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex75.Dancer;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 0, 13125);
        plan.AllowBurstWindow("p3", 53125, 61125);
        plan.AllowBurstWindow("p3", 113125, 133125);
        plan.AllowBurstWindow("p3", 173125, 181125);

        plan.OnMechanic("p3_49972_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("至高无上（全屏AOE/高伤）· 防守之桑巴", "P3 Almagest (Magical Raidwide / High) - Shield Samba (party mitigation)")
            .UseCommand("mit.party.shield_samba")
            .RetryUntilWindowEnd()
            .Confirm("shield-samba", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_49984_1", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .Note("回归重波动（全屏AOE/致死）· 治疗之华尔兹", "P3 Great Return to Nothing (Magical Raidwide / Lethal) - Curing Waltz (party heal)")
            .UseCommand("mit.party.curing_waltz")
            .RetryUntilWindowEnd()
            .Confirm("curing-waltz", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_50042_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("核心熔毁（八段分摊/高伤）· 防守之桑巴", "P3 Meltdown (Magical Multi-Hit / High) - Shield Samba (party mitigation) [8 hits]")
            .UseCommand("mit.party.shield_samba")
            .RetryUntilWindowEnd()
            .Confirm("shield-samba", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_49972_2", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .Note("至高无上（全屏AOE/高伤）· 治疗之华尔兹", "P3 Almagest (Magical Raidwide / High) - Curing Waltz (party heal)")
            .UseCommand("mit.party.curing_waltz")
            .RetryUntilWindowEnd()
            .Confirm("curing-waltz", timeoutMs: 4000, phaseBound: true);
    }
}
