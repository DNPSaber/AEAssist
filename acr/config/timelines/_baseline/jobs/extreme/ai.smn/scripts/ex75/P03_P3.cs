using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex75.Summoner;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 0, 11125);
        plan.AllowBurstWindow("p3", 53125, 61125);
        plan.AllowBurstWindow("p3", 113125, 131125);
        plan.AllowBurstWindow("p3", 173125, 181125);

        plan.OnMechanic("p3_49972_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("至高无上 (全屏AOE/高伤魔法) - 昏乱团减", "P3 Almagest (Magical Raidwide / High) - Addle (party magic mitigation)")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd()
            .Confirm("addle", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_49984_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("回归重波动 (全屏AOE/致命魔法) - 守护之光自保(覆盖后续零次元)", "P3 Great Return to Nothing (Magical Raidwide / Lethal) - Radiant Aegis (personal shield)")
            .UseCommand("mit.self.radiant_aegis")
            .RetryUntilWindowEnd()
            .Confirm("radiant-aegis", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_50042_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("核心熔毁 (连续分摊/高伤魔法) - 昏乱团减", "P3 Meltdown (Magical Multi-Hit / High) - Addle (party magic mitigation) [8 hits]")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd()
            .Confirm("addle", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_50006_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("爆炸 (连续分摊/高伤魔法) - 守护之光自保(覆盖后续至高无上)", "P3 Burst (Magical Multi-Hit / High) - Radiant Aegis (personal shield) [4 hits]")
            .UseCommand("mit.self.radiant_aegis")
            .RetryUntilWindowEnd()
            .Confirm("radiant-aegis", timeoutMs: 4000, phaseBound: true);
    }
}
