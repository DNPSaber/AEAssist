using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M9S.Dancer;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 25000);

        plan.OnMechanic("p1_45956_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("魅亡之音 · 魔法全屏高伤 → 守卫之桑巴", "P1 Killer Voice (Magical Raidwide / High) - Shield Samba (party mitigation)")
            .UseCommand("mit.party.shield_samba")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1_45942_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("共振波 · 魔法多段伤害 → 即兴表演", "P1 Blast Beat (Magical Multi-Hit / Medium) - Improvisation (party regen & shield) [12 hits]")
            .UseCommand("mit.party.improvisation")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1_45926_1", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .Note("施虐的尖啸 · 魔法全屏高伤 → 治疗之华尔兹", "P1 Sadistic Screech (Magical Raidwide / High) - Curing Waltz (party heal)")
            .UseCommand("mit.party.curing_waltz")
            .RetryUntilWindowEnd()
            .Confirm("curing-waltz", timeoutMs: 4000, phaseBound: true);
    }
}
