using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex74.Viper;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.HoldBurstWindow("p3", 28_344, 34_163);
        plan.AllowBurstWindow("p3", 34_163, 54_163);
        plan.AllowBurstWindow("p3", 91_778, 99_778);
        plan.AllowBurstWindow("p3", 154_163, 164_075);

        plan.OnMechanic("p3", "p3_45645_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 无尽狂奔（致命物理全屏AOE交牵制）", "P3 Runaway Train (Physical Raidwide / Lethal) - Feint (party physical mitigation)")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
    }
}
