using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex74.Dancer;

public sealed class P05_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 16718, 36718);
        plan.AllowBurstWindow("p5", 74333, 82333);
        plan.AllowBurstWindow("p5", 136718, 156718);

        plan.OnMechanic("p5", "p5_45669_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P5 掉落 (物理2连全屏/高伤) · 防守之桑巴90s团减", "[D3] P5 Plummet (Physical Raidwide/High, 2 hits) - Shield Samba")
            .UseCommand("mit.party.shield_samba")
            .RetryUntilWindowEnd()
            .Confirm("shield-samba", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5", "p5_45669_2", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P5 掉落 (物理3连多段/高伤) · 治疗之华尔兹群抬", "[D3] P5 Plummet (Physical MultiHit/High, 3 hits) - Curing Waltz")
            .UseCommand("mit.party.curing_waltz")
            .RetryUntilWindowEnd()
            .Confirm("curing-waltz", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5", "p5_45669_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P5 掉落 (物理3连多段/高伤) · 即兴表演团盾", "[D3] P5 Plummet (Physical MultiHit/High, 3 hits) - Improvisation")
            .UseCommand("mit.party.improvisation")
            .RetryUntilWindowEnd()
            .Confirm("improvisation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5", "p5_45669_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P5 掉落 (物理多段/轻伤) · 防守之桑巴90s团减", "[D3] P5 Plummet (Physical MultiHit/Low) - Shield Samba")
            .UseCommand("mit.party.shield_samba")
            .RetryUntilWindowEnd()
            .Confirm("shield-samba", timeoutMs: 4000, phaseBound: true);
    }
}
