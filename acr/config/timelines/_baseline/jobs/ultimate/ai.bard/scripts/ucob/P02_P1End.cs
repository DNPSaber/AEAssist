using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.Bard;

public sealed class P02_P1EndScript : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1-end");

        plan.OnMechanic("p1-end", "p1-end_9912_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P1-END 天崩地裂（Magical/Raidwide/High）· 行吟团减（Lv56）", "[D3] P1-END Heavensfall (Magical Raidwide / High) - Troubadour (party mit, Lv56)")
            .UseCommand("mit.party.troubadour")
            .RetryUntilWindowEnd()
            .Confirm("troubadour", timeoutMs: 4000, phaseBound: true);
    }
}
