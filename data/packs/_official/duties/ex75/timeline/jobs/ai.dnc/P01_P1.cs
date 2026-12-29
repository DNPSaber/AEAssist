using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex75.Dancer;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 25000);
        plan.AllowBurstWindow("p1", 65000, 73000);
        plan.AllowBurstWindow("p1", 125000, 145000);

        plan.OnMechanic("p1", "p1_49984_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] 回归重波动 (魔法全屏/致命) · 防守之桑巴90s团减", "[D3] P1 Great Return to Nothing (Magical Raidwide/Lethal) - Shield Samba")
            .UseCommand("mit.party.shield_samba")
            .RetryUntilWindowEnd()
            .Confirm("shield-samba", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1", "p1_50044_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] 深度冻结 (魔法2连全屏/致命) · 防守之桑巴90s团减", "[D3] P1 Deep Freeze (Magical Raidwide/Lethal, 2 hits) - Shield Samba")
            .UseCommand("mit.party.shield_samba")
            .RetryUntilWindowEnd()
            .Confirm("shield-samba", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1", "p1_50049_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] 流星雨2 (魔法全屏/致命) · 即兴表演团盾", "[D3] P1 Meteorain 2 (Magical Raidwide/Lethal) - Improvisation")
            .UseCommand("mit.party.improvisation")
            .RetryUntilWindowEnd()
            .Confirm("improvisation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1", "p1_50042_1", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] 核心熔毁 (魔法8连分摊/高伤) · 治疗之华尔兹群抬", "[D3] P1 Meltdown (Magical MultiHit/High, 8 hits) - Curing Waltz")
            .UseCommand("mit.party.curing_waltz")
            .RetryUntilWindowEnd()
            .Confirm("curing-waltz", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1", "p1_50049_2", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] 流星雨2 (魔法全屏/致命) · 治疗之华尔兹群抬", "[D3] P1 Meteorain 2 (Magical Raidwide/Lethal) - Curing Waltz")
            .UseCommand("mit.party.curing_waltz")
            .RetryUntilWindowEnd()
            .Confirm("curing-waltz", timeoutMs: 4000, phaseBound: true);
    }
}
