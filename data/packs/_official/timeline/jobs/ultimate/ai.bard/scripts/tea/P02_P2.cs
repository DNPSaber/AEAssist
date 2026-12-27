using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Tea.Bard;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 92_805, 112_805);

        plan.OnMechanic("p2_18882_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P2 龙卷风（Magical/Raidwide/High）· 行吟 · 远敏90s团减", "[D3] P2 Whirlwind (Magical Raidwide / High) - Troubadour - ranged 90s party mit")
            .UseCommand("mit.party.troubadour")
            .RetryUntilWindowEnd()
            .Confirm("troubadour", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_18882_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P2 龙卷风（Magical/Raidwide/High）· 大地神的抒情恋歌", "[D3] P2 Whirlwind (Magical Raidwide / High) - Nature's Minne")
            .UseCommand("mit.party.natures_minne")
            .RetryUntilWindowEnd()
            .Confirm("natures-minne", timeoutMs: 4000, phaseBound: true);
    }
}
