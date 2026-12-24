using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex75.BlackMage;

public sealed class P04_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 50030, 70030);

        plan.OnMechanic("p4_49985_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("聚能波动 (终盘魔法死刑) · 魔罩吸收自保", "P4 Passage of Naught (Magical Tankbuster / Medium) - Manaward (personal shield) [finale]")
            .UseCommand("mit.self.manaward")
            .RetryUntilWindowEnd()
            .Confirm("manaward", timeoutMs: 4000, phaseBound: true);
    }
}
