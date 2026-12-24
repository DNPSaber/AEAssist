using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Viper;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 49_682, 57_682);
        plan.HoldBurstWindow("p3", 64_618, 84_311);

        plan.OnMechanic("p3_26820_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 双剑英灵·幻象冲三连击（首击前交牵制覆盖全段）", "P3 Mirage Dive (Physical Tankbuster / High) - Feint (party physical mitigation) [3 hits]")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
    }
}
