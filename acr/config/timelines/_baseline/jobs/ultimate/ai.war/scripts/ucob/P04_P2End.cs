using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.Warrior;

public sealed class P04_P2EndScript : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2-end");

        plan.OnMechanic("p2-end", "p2-end_9939_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2-END 灵灾之焰（Magical/Raidwide/Lethal）· 雪仇团减", "[ST] P2-END Calamitous Blaze (Magical Raidwide / Lethal) - Reprisal (party mit)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2-end", "p2-end_9939_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2-END 灵灾之焰（Magical/Raidwide/Lethal）· 摆脱群盾", "[ST] P2-END Calamitous Blaze (Magical Raidwide / Lethal) - Shake It Off (party shield)")
            .UseCommand("mit.party.shake_it_off")
            .RetryUntilWindowEnd()
            .Confirm("shake-it-off", timeoutMs: 4000, phaseBound: true);
    }
}
