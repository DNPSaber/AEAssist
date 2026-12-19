using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dmad.Viper;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5_000, 25_000);
        plan.AllowBurstWindow("p1", 65_000, 73_000);
        plan.AllowBurstWindow("p1", 125_000, 145_000);
        plan.AllowBurstWindow("p1", 185_000, 193_000);

        plan.OnMechanic("p1_49746_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 凯夫卡·起手高伤物理平A与恶狠狠毁荡（交牵制）", "P1 Attack (Physical Tankbuster / High) - Feint (party physical mitigation) [opener, tank swap, 3 hits]")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_49746_10", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 凯夫卡·中后段高伤物理平A（覆盖死刑窗口交牵制）", "P1 Attack (Physical Tankbuster / High) - Feint (party physical mitigation) [tank swap, 4 hits]")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
    }
}
