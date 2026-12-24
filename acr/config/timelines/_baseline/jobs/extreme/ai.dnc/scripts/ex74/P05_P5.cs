using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex74.Dancer;

public sealed class P05_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 16718, 36718);
        plan.AllowBurstWindow("p5", 74333, 82333);
        plan.AllowBurstWindow("p5", 136718, 156718);

        plan.OnMechanic("p5_45669_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("掉落（全屏AOE/高伤）· 防守之桑巴", "P5 Plummet (Physical Raidwide / High) - Shield Samba (party mitigation) [2 hits]")
            .UseCommand("mit.party.shield_samba")
            .RetryUntilWindowEnd()
            .Confirm("shield-samba", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_45669_2", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .Note("掉落（连续分摊/高伤）· 治疗之华尔兹", "P5 Plummet (Physical Multi-Hit / High) - Curing Waltz (party heal) [3 hits]")
            .UseCommand("mit.party.curing_waltz")
            .RetryUntilWindowEnd()
            .Confirm("curing-waltz", timeoutMs: 4000, phaseBound: true);
    }
}
