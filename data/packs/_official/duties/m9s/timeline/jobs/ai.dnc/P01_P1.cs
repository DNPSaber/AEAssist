using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M9S.Dancer;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 25000);

        plan.OnMechanic("p1", "p1_45955_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] 粗暴之雨 (魔法多段/中伤) · 守卫之桑巴90s团减", "[D3] P1 Brutal Rain (Magical MultiHit/Med, 3 hits) - Shield Samba")
            .UseCommand("mit.party.shield_samba")
            .RetryUntilWindowEnd()
            .Confirm("shield-samba", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1", "p1_45942_1", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] 共振波 (魔法多段/中伤) · 治疗之华尔兹群抬", "[D3] P1 Blast Beat (Magical MultiHit/Med, 12 hits) - Curing Waltz")
            .UseCommand("mit.party.curing_waltz")
            .RetryUntilWindowEnd()
            .Confirm("curing-waltz", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1", "p1_45926_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] 施虐的尖啸 (魔法全屏/高伤) · 即兴表演团盾", "[D3] P1 Sadistic Screech (Magical Raidwide/High) - Improvisation")
            .UseCommand("mit.party.improvisation")
            .RetryUntilWindowEnd();
    }
}
