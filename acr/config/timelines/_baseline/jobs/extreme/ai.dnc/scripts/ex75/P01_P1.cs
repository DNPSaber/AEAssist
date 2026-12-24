using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex75.Dancer;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 25000);
        plan.AllowBurstWindow("p1", 65000, 73000);
        plan.AllowBurstWindow("p1", 125000, 145000);

        plan.OnMechanic("p1_49984_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("回归重波动（全屏AOE/致死）· 防守之桑巴", "P1 Great Return to Nothing (Magical Raidwide / Lethal) - Shield Samba (party mitigation)")
            .UseCommand("mit.party.shield_samba")
            .RetryUntilWindowEnd()
            .Confirm("shield-samba", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_50042_1", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .Note("核心熔毁（八段分摊/高伤）· 治疗之华尔兹", "P1 Meltdown (Magical Multi-Hit / High) - Curing Waltz (party heal) [8 hits]")
            .UseCommand("mit.party.curing_waltz")
            .RetryUntilWindowEnd()
            .Confirm("curing-waltz", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_50044_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("深度冻结（全屏AOE/致死）· 防守之桑巴", "P1 Deep Freeze (Magical Raidwide / Lethal) - Shield Samba (party mitigation) [2 hits]")
            .UseCommand("mit.party.shield_samba")
            .RetryUntilWindowEnd()
            .Confirm("shield-samba", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_50049_2", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .Note("流星雨（全屏AOE/致死）· 治疗之华尔兹", "P1 Meteorain (Magical Raidwide / Lethal) - Curing Waltz (party heal)")
            .UseCommand("mit.party.curing_waltz")
            .RetryUntilWindowEnd()
            .Confirm("curing-waltz", timeoutMs: 4000, phaseBound: true);
    }
}
