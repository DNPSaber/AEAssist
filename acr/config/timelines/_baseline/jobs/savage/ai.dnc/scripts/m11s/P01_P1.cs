using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M11S.Dancer;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 25000);
        plan.AllowBurstWindow("p1", 65000, 73000);

        plan.OnMechanic("p1_46086_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("天顶的主宰 · 物理全屏致命 → 守卫之桑巴", "P1 Crown of Arcadia (Physical Raidwide / Lethal) - Shield Samba (party mitigation)")
            .UseCommand("mit.party.shield_samba")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1_46107_1", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .Note("重打击 · 物理全屏高伤 → 治疗之华尔兹", "P1 Heavy Weight (Physical Raidwide / High) - Curing Waltz (party heal)")
            .UseCommand("mit.party.curing_waltz")
            .RetryUntilWindowEnd()
            .Confirm("curing-waltz", timeoutMs: 4000, phaseBound: true);
    }
}
