using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M10S.Dancer;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 25000);
        plan.AllowBurstWindow("p1", 65000, 73000);

        plan.OnMechanic("p1", "p1_46538_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P1 火浪回切（Magical/Raidwide/High）· 守卫之桑巴团减", "[D3] P1 Cutback Blaze (Magical Raidwide / High) - Shield Samba (party mitigation)")
            .UseCommand("mit.party.shield_samba")
            .RetryUntilWindowEnd()
            .Confirm("shield-samba", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1", "p1_46520_1", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P1 斗志昂扬（Magical/Raidwide/Medium）· 治疗之华尔兹群抬", "[D3] P1 Divers' Dare (Magical Raidwide / Medium) - Curing Waltz (party heal)")
            .UseCommand("mit.party.curing_waltz")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1", "p1_46529_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P1 空中旋火（Magical/MultiHit/Medium）· 即兴表演团盾缓回", "[D3] P1 Alley-oop Inferno (Magical MultiHit / Medium) - Improvisation (party shield & regen)")
            .UseCommand("mit.party.improvisation")
            .RetryUntilWindowEnd();
    }
}
