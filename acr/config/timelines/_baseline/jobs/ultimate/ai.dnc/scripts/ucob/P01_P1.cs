using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.Dancer;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 25000);
        plan.AllowBurstWindow("p1", 65000, 73000);
        plan.AllowBurstWindow("p1", 125000, 135645);

        plan.OnMechanic("p1", "p1_9900_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P1 火球（Magical/Raidwide/Lethal）· 防守之桑巴团减（Lv56）", "[D3] P1 Fireball (Magical Raidwide / Lethal) - Shield Samba (party mit, Lv56)")
            .UseCommand("mit.party.shield_samba")
            .RetryUntilWindowEnd()
            .Confirm("shield-samba", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1", "p1_9900_1", TimelineAnchor.Impact, leadMs: 500, windowMs: 1500)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P1 火球 · 治疗之华尔兹（Lv52）", "[D3] P1 Fireball - Curing Waltz (Lv52)")
            .UseCommand("mit.party.curing_waltz")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1", "p1_9900_2", TimelineAnchor.Impact, leadMs: 500, windowMs: 1500)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P1 火球 · 治疗之华尔兹（Lv52）", "[D3] P1 Fireball - Curing Waltz (Lv52)")
            .UseCommand("mit.party.curing_waltz")
            .RetryUntilWindowEnd();
    }
}
