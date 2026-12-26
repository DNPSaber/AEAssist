using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M10S.Summoner;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 23000);
        plan.AllowBurstWindow("p1", 65000, 73000);

        plan.OnMechanic("p1", "p1_46538_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] P1 火浪回切（Magical/Raidwide/High）· 昏乱魔法团减", "[D4] P1 Cutback Blaze (Magical Raidwide / High) - Addle (party magic mitigation)")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1", "p1_46538_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] P1 火浪回切（Magical/Raidwide/High）· 守护之光个人护盾", "[D4] P1 Cutback Blaze (Magical Raidwide / High) - Radiant Aegis (personal shield)")
            .UseCommand("mit.self.radiant_aegis")
            .RetryUntilWindowEnd();
    }
}
