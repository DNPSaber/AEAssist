using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M9S.Dancer;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 37091, 45091);
        plan.AllowBurstWindow("p3", 97091, 117091);

        plan.OnMechanic("p3", "p3_45935_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] 致命的闭幕曲 (魔法全屏/致命) · 守卫之桑巴90s团减", "[D3] P3 Finale Fatale (Magical Raidwide/Lethal) - Shield Samba")
            .UseCommand("mit.party.shield_samba")
            .RetryUntilWindowEnd()
            .Confirm("shield-samba", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_45938_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] 贪欲无厌 (魔法全屏/高伤) · 守卫之桑巴90s团减", "[D3] P3 Insatiable Thirst (Magical Raidwide/High) - Shield Samba")
            .UseCommand("mit.party.shield_samba")
            .RetryUntilWindowEnd()
            .Confirm("shield-samba", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_45942_1", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] 共振波 (魔法多段/中伤) · 治疗之华尔兹群抬", "[D3] P3 Blast Beat (Magical MultiHit/Med, 8 hits) - Curing Waltz")
            .UseCommand("mit.party.curing_waltz")
            .RetryUntilWindowEnd()
            .Confirm("curing-waltz", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_45970_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] 以太流失 (魔法多段/高伤) · 即兴表演团盾", "[D3] P3 Aetherletting (Magical MultiHit/High, 6 hits) - Improvisation")
            .UseCommand("mit.party.improvisation")
            .RetryUntilWindowEnd();
    }
}
