using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Fru.Viper;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5_000, 25_000);
        plan.AllowBurstWindow("p1", 125_000, 145_000);

        plan.OnMechanic("p1_40116_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 破坏者·高伤平A死刑（起手后致命物理平A交牵制）", "P1 Attack (Physical Tankbuster / Lethal) - Feint (party physical mitigation) [opener, tank swap, 2 hits]")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
    }
}
