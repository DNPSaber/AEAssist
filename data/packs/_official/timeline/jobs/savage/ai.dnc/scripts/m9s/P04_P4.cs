using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M9S.Dancer;

public sealed class P04_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 14607, 22607);
        plan.AllowBurstWindow("p4", 74607, 94607);
        plan.AllowBurstWindow("p4", 134607, 142607);
        plan.AllowBurstWindow("p4", 194607, 214607);

        plan.OnMechanic("p4", "p4_45936_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] 致命的闭幕曲 (魔法全屏/致命) · 守卫之桑巴90s团减", "[D3] P4 Finale Fatale (Magical Raidwide/Lethal) - Shield Samba")
            .UseCommand("mit.party.shield_samba")
            .RetryUntilWindowEnd()
            .Confirm("shield-samba", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4", "p4_45955_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] 粗暴之雨 (魔法收尾AOE/中伤) · 守卫之桑巴90s团减", "[D3] P4 Brutal Rain (Magical Raidwide/Med, finale) - Shield Samba")
            .UseCommand("mit.party.shield_samba")
            .RetryUntilWindowEnd()
            .Confirm("shield-samba", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4", "p4_45956_1", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] 魅亡之音1 (魔法全屏/高伤) · 治疗之华尔兹群抬", "[D3] P4 Killer Voice 1 (Magical Raidwide/High) - Curing Waltz")
            .UseCommand("mit.party.curing_waltz")
            .RetryUntilWindowEnd()
            .Confirm("curing-waltz", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4", "p4_45933_1", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] 全场杀伤 (魔法全屏/高伤) · 治疗之华尔兹群抬", "[D3] P4 Crowd Kill (Magical Raidwide/High) - Curing Waltz")
            .UseCommand("mit.party.curing_waltz")
            .RetryUntilWindowEnd()
            .Confirm("curing-waltz", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4", "p4_45985_1", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] 血锁牢狱 (魔法全屏/高伤) · 治疗之华尔兹群抬", "[D3] P4 Bloody Bondage (Magical Raidwide/High, 2 hits) - Curing Waltz")
            .UseCommand("mit.party.curing_waltz")
            .RetryUntilWindowEnd()
            .Confirm("curing-waltz", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4", "p4_45956_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] 魅亡之音2 (魔法全屏/高伤) · 即兴表演团盾", "[D3] P4 Killer Voice 2 (Magical Raidwide/High) - Improvisation")
            .UseCommand("mit.party.improvisation")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4", "p4_45985_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] 血锁牢狱 (魔法全屏/高伤) · 即兴表演团盾", "[D3] P4 Bloody Bondage (Magical Raidwide/High, 2 hits) - Improvisation")
            .UseCommand("mit.party.improvisation")
            .RetryUntilWindowEnd();
    }
}
