using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dmad.Summoner;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 23000);
        plan.AllowBurstWindow("p1", 65000, 73000);
        plan.AllowBurstWindow("p1", 125000, 143000);
        plan.AllowBurstWindow("p1", 185000, 193000);

        plan.OnMechanic("p1_50722_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] P1 制裁之光（Magical/Raidwide/Lethal）· 昏乱 · 昏乱(魔法)", "[D4] P1 Light of Judgment (Magical Raidwide / Lethal) - Addle - Addle (Magical)")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd()
            .Confirm("addle", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_50722_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] P1 制裁之光（Magical/Raidwide/Lethal）· 守护之光", "[D4] P1 Light of Judgment (Magical Raidwide / Lethal) - Radiant Aegis")
            .UseCommand("mit.self.radiant_aegis")
            .RetryUntilWindowEnd();
    }
}
