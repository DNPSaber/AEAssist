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

        plan.OnMechanic("p3", "p3_45680_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P3 无控急行 (物理全屏/致命) · 牵制物理团减", "[D2] P3 Unlimited Express (Physical Raidwide/Lethal) - Feint (Physical, staggered)")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_45645_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P3 无尽狂奔 (物理全屏/致命) · 牵制物理团减", "[D1] P3 Runaway Train (Physical Raidwide/Lethal) - Feint (Physical, staggered)")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
    }
}
