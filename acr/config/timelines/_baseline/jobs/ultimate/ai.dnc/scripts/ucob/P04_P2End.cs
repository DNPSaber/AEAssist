using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.Dancer;

public sealed class P04_P2EndScript : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2-end");

        plan.OnMechanic("p2-end", "p2-end_9939_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P2-END 灵灾之焰（Magical/Raidwide/Lethal）· 防守之桑巴团减（Lv56）", "[D3] P2-END Calamitous Blaze (Magical Raidwide / Lethal) - Shield Samba (party mit, Lv56)")
            .UseCommand("mit.party.shield_samba")
            .RetryUntilWindowEnd()
            .Confirm("shield-samba", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2-end", "p2-end_9939_1", TimelineAnchor.Impact, leadMs: 500, windowMs: 1500)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P2-END 灵灾之焰 · 治疗之华尔兹（Lv52）", "[D3] P2-END Calamitous Blaze - Curing Waltz (Lv52)")
            .UseCommand("mit.party.curing_waltz")
            .RetryUntilWindowEnd();
    }
}
