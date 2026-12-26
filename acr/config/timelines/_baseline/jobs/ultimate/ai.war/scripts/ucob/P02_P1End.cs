using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.Warrior;

public sealed class P02_P1EndScript : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1-end");

        plan.OnMechanic("p1-end", "p1-end_9912_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P1-END 天崩地裂（Magical/Raidwide/High）· 摆脱群盾", "[ST] P1-END Heavensfall (Magical Raidwide / High) - Shake It Off (party shield)")
            .UseCommand("mit.party.shake_it_off")
            .RetryUntilWindowEnd()
            .Confirm("shake-it-off", timeoutMs: 4000, phaseBound: true);
    }
}
