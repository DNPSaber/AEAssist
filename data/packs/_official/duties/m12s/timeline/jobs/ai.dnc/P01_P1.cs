using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M12S.Dancer;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 25000);
        plan.AllowBurstWindow("p1", 65000, 73000);
        plan.AllowBurstWindow("p1", 125000, 145000);
        plan.AllowBurstWindow("p1", 185000, 193000);

        plan.OnMechanic("p1_46295_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] 补天之手 (Raidwide/Magical/Lethal) · 守卫之桑巴团减", "[D3] The Fixer (Magical Raidwide / Lethal) - Shield Samba (party mit)")
            .UseCommand("mit.party.shield_samba")
            .RetryUntilWindowEnd()
            .Confirm("shield-samba", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_46295_1", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] 补天之手 (Raidwide/Magical/Lethal) · 治疗之华尔兹团血回复", "[D3] The Fixer (Magical Raidwide / Lethal) - Curing Waltz (party heal)")
            .UseCommand("mit.party.curing_waltz")
            .RetryUntilWindowEnd()
            .Confirm("curing-waltz", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_46254_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] 细胞轰炸 (Raidwide/Magical/Lethal) · 即兴表演团队辅助", "[D3] Fourth-wall Fusion (Magical Raidwide / Lethal) - Improvisation (party utility)")
            .UseCommand("mit.party.improvisation")
            .RetryUntilWindowEnd()
            .Confirm("improvisation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_46295_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] 补天之手 (Raidwide/Magical/Lethal) · 守卫之桑巴团减", "[D3] The Fixer (Magical Raidwide / Lethal) - Shield Samba (party mit)")
            .UseCommand("mit.party.shield_samba")
            .RetryUntilWindowEnd()
            .Confirm("shield-samba", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_46295_2", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] 补天之手 (Raidwide/Magical/Lethal) · 治疗之华尔兹团血回复", "[D3] The Fixer (Magical Raidwide / Lethal) - Curing Waltz (party heal)")
            .UseCommand("mit.party.curing_waltz")
            .RetryUntilWindowEnd()
            .Confirm("curing-waltz", timeoutMs: 4000, phaseBound: true);
    }
}
