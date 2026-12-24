using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex74.Dragoon;

public sealed class P05_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 16718, 36718);
        plan.AllowBurstWindow("p5", 74333, 82333);
        plan.AllowBurstWindow("p5", 136718, 156718);

        plan.OnMechanic("p5_45706_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("脱轨捶打物理死刑连击：牵制覆盖前两段物理死刑（07.1s与10.0s）", "P5 Derailment Siege (Physical Tankbuster / Lethal) - Feint (party physical mitigation) [3 hits]")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
    }
}
