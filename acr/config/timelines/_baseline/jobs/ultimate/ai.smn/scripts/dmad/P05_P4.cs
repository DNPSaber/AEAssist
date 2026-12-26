using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dmad.Summoner;

public sealed class P05_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 73898, 91898);
        plan.AllowBurstWindow("p4", 133898, 141898);
        plan.AllowBurstWindow("p4", 193898, 211898);
        plan.AllowBurstWindow("p4", 253898, 261898);

        plan.OnMechanic("p4_47864_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] P4 致命八段连击（Magical/MultiHit/Lethal）· 昏乱 · 昏乱(魔法)", "[D4] P4 Lethal 8-Hit Multi (47864) (Magical MultiHit / Lethal) - Addle - Addle (Magical)")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd()
            .Confirm("addle", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_47850_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] P4 致命全屏AOE（Magical/Raidwide/Lethal）· 守护之光", "[D4] P4 Lethal Raidwide (47850) (Magical Raidwide / Lethal) - Radiant Aegis")
            .UseCommand("mit.self.radiant_aegis")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4_47868_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] P4 致命三段AOE #1（Magical/MultiHit/Lethal）· 昏乱 · 昏乱(魔法)", "[D4] P4 Lethal 3-Hit Multi #1 (47868) (Magical MultiHit / Lethal) - Addle - Addle (Magical)")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd()
            .Confirm("addle", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_47856_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] P4 转场前致命AOE（Magical/Raidwide/Lethal）· 守护之光", "[D4] P4 Pre-Exit Raidwide (47856) (Magical Raidwide / Lethal) - Radiant Aegis")
            .UseCommand("mit.self.radiant_aegis")
            .RetryUntilWindowEnd();
    }
}
