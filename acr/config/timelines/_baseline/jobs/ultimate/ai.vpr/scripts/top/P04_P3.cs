using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Viper;

public sealed class P04_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3", "p3-end");

        plan.AllowBurstWindow("p3", 0, 4_071);
        plan.AllowBurstWindow("p3", 41_977, 49_977);
        plan.AllowBurstWindow("p3", 104_071, 124_071);

        plan.OnMechanic("p3_31744_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 你好世界·起手高伤物理平A（交牵制）", "P3 Attack (Physical Tankbuster / High) - Feint (party physical mitigation) [opener, tank swap, 4 hits]")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_31744_6", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 末段物理平A（严重错误后坦克压力期交牵制）", "P3 Attack (Physical Tankbuster / Medium) - Feint (party physical mitigation) [3 hits]")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
    }
}
