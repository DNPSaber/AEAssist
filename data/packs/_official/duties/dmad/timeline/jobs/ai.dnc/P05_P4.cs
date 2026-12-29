using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dmad.Dancer;

public sealed class P05_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 73898, 93898);
        plan.AllowBurstWindow("p4", 133898, 141898);
        plan.AllowBurstWindow("p4", 193898, 213898);
        plan.AllowBurstWindow("p4", 253898, 261898);

        plan.OnMechanic("p4_47864_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P4 致命八段连击（Magical/MultiHit/Lethal）· 防守之桑巴 · 90s团减", "[D3] P4 Lethal 8-Hit Multi (47864) (Magical MultiHit / Lethal) - Shield Samba - 90s party mit")
            .UseCommand("mit.party.shield_samba")
            .RetryUntilWindowEnd()
            .Confirm("shield-samba", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_47864_1", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P4 致命八段连击（Magical/MultiHit/Lethal）· 治疗之华尔兹", "[D3] P4 Lethal 8-Hit Multi (47864) (Magical MultiHit / Lethal) - Curing Waltz")
            .UseCommand("mit.party.curing_waltz")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4_47868_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P4 致命三段AOE #1（Magical/MultiHit/Lethal）· 防守之桑巴 · 90s团减", "[D3] P4 Lethal 3-Hit Multi #1 (47868) (Magical MultiHit / Lethal) - Shield Samba - 90s party mit")
            .UseCommand("mit.party.shield_samba")
            .RetryUntilWindowEnd()
            .Confirm("shield-samba", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_47868_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P4 致命三段AOE #2（Magical/MultiHit/Lethal）· 即兴表演", "[D3] P4 Lethal 3-Hit Multi #2 (47868) (Magical MultiHit / Lethal) - Improvisation")
            .UseCommand("mit.party.improvisation")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4_47868_4", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P4 致命三段AOE #2（Magical/MultiHit/Lethal）· 治疗之华尔兹", "[D3] P4 Lethal 3-Hit Multi #2 (47868) (Magical MultiHit / Lethal) - Curing Waltz")
            .UseCommand("mit.party.curing_waltz")
            .RetryUntilWindowEnd();
    }
}
