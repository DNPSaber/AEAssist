using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex75.Summoner;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 23000);
        plan.AllowBurstWindow("p1", 65000, 73000);
        plan.AllowBurstWindow("p1", 125000, 143000);

        plan.OnMechanic("p1_49984_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("回归重波动 (全屏AOE/致命魔法) - 昏乱团减", "P1 Great Return to Nothing (Magical Raidwide / Lethal) - Addle (party magic mitigation)")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd()
            .Confirm("addle", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_50042_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("核心熔毁 (连续分摊/高伤魔法) - 守护之光自保", "P1 Meltdown (Magical Multi-Hit / High) - Radiant Aegis (personal shield) [8 hits]")
            .UseCommand("mit.self.radiant_aegis")
            .RetryUntilWindowEnd()
            .Confirm("radiant-aegis", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_50035_1", TimelineAnchor.Impact, leadMs: 11000, windowMs: 2000)
            .Note("集束波动 (全屏AOE/高伤魔法) - 提前开启守护之光(覆盖后续深度冻结/流星雨)", "P1 Dense Emptiness (Magical Raidwide / High) - Radiant Aegis (personal shield) [2 hits]")
            .UseCommand("mit.self.radiant_aegis")
            .RetryUntilWindowEnd()
            .Confirm("radiant-aegis", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_50044_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("深度冻结 (全屏AOE/致命魔法) - 昏乱团减(覆盖后续流星雨)", "P1 Deep Freeze (Magical Raidwide / Lethal) - Addle (party magic mitigation) [2 hits]")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd()
            .Confirm("addle", timeoutMs: 4000, phaseBound: true);
    }
}
