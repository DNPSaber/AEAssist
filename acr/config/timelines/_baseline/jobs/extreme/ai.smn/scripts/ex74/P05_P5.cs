using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex74.Summoner;

public sealed class P05_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 16718, 34718);
        plan.AllowBurstWindow("p5", 74333, 82333);
        plan.AllowBurstWindow("p5", 136718, 154718);

        plan.OnMechanic("p5_45707_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("脱轨捶打 (死刑/致命物理) - 爆发前开启守护之光(持续覆盖掉落)", "P5 Derailment Siege (Physical Tankbuster / Lethal) - Radiant Aegis (personal shield)")
            .UseCommand("mit.self.radiant_aegis")
            .RetryUntilWindowEnd()
            .Confirm("radiant-aegis", timeoutMs: 4000, phaseBound: true);
    }
}
