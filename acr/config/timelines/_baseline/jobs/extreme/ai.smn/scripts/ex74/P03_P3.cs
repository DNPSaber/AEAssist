using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex74.Summoner;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.HoldBurstWindow("p3", 28344, 34163);
        plan.AllowBurstWindow("p3", 34163, 52163);
        plan.AllowBurstWindow("p3", 91778, 99778);
        plan.AllowBurstWindow("p3", 154163, 164075);

        plan.OnMechanic("p3_45680_1", TimelineAnchor.Impact, leadMs: 6000, windowMs: 2000)
            .Note("无控急行 (全屏AOE/致命物理) - 转场前开启守护之光自保", "P3 Unlimited Express (Physical Raidwide / Lethal) - Radiant Aegis (personal shield) [pre-intermission]")
            .UseCommand("mit.self.radiant_aegis")
            .RetryUntilWindowEnd()
            .Confirm("radiant-aegis", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_45645_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("无尽狂奔 (全屏AOE/致命物理) - 守护之光自保", "P3 Runaway Train (Physical Raidwide / Lethal) - Radiant Aegis (personal shield)")
            .UseCommand("mit.self.radiant_aegis")
            .RetryUntilWindowEnd()
            .Confirm("radiant-aegis", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_45699_1", TimelineAnchor.Impact, leadMs: 5000, windowMs: 2000)
            .Note("冲击波 (全屏AOE/高伤魔法) - 昏乱团减", "P3 Shockwave (Magical Raidwide / High) - Addle (party magic mitigation)")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd()
            .Confirm("addle", timeoutMs: 4000, phaseBound: true);
    }
}
