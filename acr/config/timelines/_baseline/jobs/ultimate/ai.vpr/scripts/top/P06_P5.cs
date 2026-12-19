using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Viper;

public sealed class P06_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 19_301, 38_705);

        plan.OnMechanic("p5_31745_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 德尔塔·高伤物理平A与一运前摇（交牵制）", "P5 Attack (Physical Tankbuster / High) - Feint (party physical mitigation) [tank swap]")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
    }
}
