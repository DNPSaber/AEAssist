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

        plan.OnMechanic("p3", "p3_45680_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] P3 无控急行 (物理全屏/致命) · 守护之光AoE护盾", "[D4] P3 Unlimited Express (Physical Raidwide/Lethal) - Radiant Aegis (AoE)")
            .UseCommand("mit.self.radiant_aegis")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3", "p3_45645_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] P3 无尽狂奔 (物理全屏/致命) · 守护之光AoE护盾", "[D4] P3 Runaway Train (Physical Raidwide/Lethal) - Radiant Aegis (AoE)")
            .UseCommand("mit.self.radiant_aegis")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3", "p3_45699_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] P3 冲击波 (魔法全屏/高伤) · 昏乱魔法团减", "[D4] P3 Shockwave (Magical Raidwide/High) - Addle (magic)")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd()
            .Confirm("addle", timeoutMs: 4000, phaseBound: true);
    }
}
