using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.Dancer;

public sealed class P04_P2EndScript : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2-end");

        plan.OnMechanic("p2-end_9939_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 灵灾之焰（转场致命AOE交防守之桑巴）", "P2 Calamitous Blaze (Magical Raidwide / Lethal) - Shield Samba (party mitigation) [intermission]")
            .UseCommand("mit.party.shield_samba")
            .RetryUntilWindowEnd();
    }
}
