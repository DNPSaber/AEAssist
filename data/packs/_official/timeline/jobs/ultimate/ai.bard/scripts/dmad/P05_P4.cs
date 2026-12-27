using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dmad.Bard;

public sealed class P05_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 73_898, 93_898);
        plan.AllowBurstWindow("p4", 193_898, 213_898);

        plan.OnMechanic("p4_47864_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P4 致命八段连击（Magical/MultiHit/Lethal）· 大地神的抒情恋歌", "[D3] P4 Lethal 8-Hit Multi (47864) (Magical MultiHit / Lethal) - Nature's Minne")
            .UseCommand("mit.party.natures_minne")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4_47864_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P4 致命八段连击（Magical/MultiHit/Lethal）· 行吟 · 90s团减", "[D3] P4 Lethal 8-Hit Multi (47864) (Magical MultiHit / Lethal) - Troubadour - 90s party mit")
            .UseCommand("mit.party.troubadour")
            .RetryUntilWindowEnd()
            .Confirm("troubadour", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_47868_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P4 致命三段AOE #1（Magical/MultiHit/Lethal）· 行吟 · 90s团减", "[D3] P4 Lethal 3-Hit Multi #1 (47868) (Magical MultiHit / Lethal) - Troubadour - 90s party mit")
            .UseCommand("mit.party.troubadour")
            .RetryUntilWindowEnd()
            .Confirm("troubadour", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_47868_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P4 致命三段AOE #2（Magical/MultiHit/Lethal）· 大地神的抒情恋歌", "[D3] P4 Lethal 3-Hit Multi #2 (47868) (Magical MultiHit / Lethal) - Nature's Minne")
            .UseCommand("mit.party.natures_minne")
            .RetryUntilWindowEnd();
    }
}
