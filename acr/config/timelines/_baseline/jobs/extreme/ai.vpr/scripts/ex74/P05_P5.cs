using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex74.Viper;

public sealed class P05_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 16_718, 36_718);
        plan.AllowBurstWindow("p5", 74_333, 82_333);
        plan.AllowBurstWindow("p5", 136_718, 156_718);

        plan.OnMechanic("p5", "p5_45706_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 脱轨捶打（双段致命物理死刑前交牵制）", "P5 Derailment Siege (Physical Tankbuster / Lethal) - Feint (party physical mitigation) [3 hits]")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
    }
}
