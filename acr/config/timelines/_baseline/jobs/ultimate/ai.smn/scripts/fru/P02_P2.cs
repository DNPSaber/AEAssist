using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Fru.Summoner;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 17047, 25047);
        plan.AllowBurstWindow("p2", 77047, 95047);
        plan.HoldBurstWindow("p2", 179036, 204787);
        plan.AllowBurstWindow("p2", 204787, 222787);
        plan.AllowBurstWindow("p2", 257047, 265047);

        plan.OnMechanic("p2_40197_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] P2 钻石星尘（Magical/Raidwide/Lethal）· 昏乱", "[D4] P2 Diamond Dust (Magical Raidwide / Lethal) - Addle")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_40197_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] P2 钻石星尘（Magical/Raidwide/Lethal）· 守护之光", "[D4] P2 Diamond Dust (Magical Raidwide / Lethal) - Radiant Aegis")
            .UseCommand("mit.self.radiant_aegis")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_40212_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] P2 光之失控（Magical/Raidwide/Lethal）· 昏乱", "[D4] P2 Light Rampant (Magical Raidwide / Lethal) - Addle")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_40212_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] P2 光之失控（Magical/Raidwide/Lethal）· 守护之光", "[D4] P2 Light Rampant (Magical Raidwide / Lethal) - Radiant Aegis")
            .UseCommand("mit.self.radiant_aegis")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_40226_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] P2 融合光波（Magical/Raidwide/Lethal）· 守护之光", "[D4] P2 Junction (Magical Raidwide / Lethal) - Radiant Aegis")
            .UseCommand("mit.self.radiant_aegis")
            .RetryUntilWindowEnd();
    }
}
