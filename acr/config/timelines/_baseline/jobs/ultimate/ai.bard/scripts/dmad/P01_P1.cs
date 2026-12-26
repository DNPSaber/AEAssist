using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dmad.Bard;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5_000, 25_000);
        plan.AllowBurstWindow("p1", 125_000, 145_000);

        plan.OnMechanic("p1_47786_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P1 爆炸（Magical/MultiHit/Lethal）· 行吟 · 90s团减", "[D3] P1 Explosion (Magical MultiHit / Lethal) - Troubadour - 90s party mit")
            .UseCommand("mit.party.troubadour")
            .RetryUntilWindowEnd()
            .Confirm("troubadour", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_50722_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P1 制裁之光（Magical/Raidwide/Lethal）· 大地神的抒情恋歌", "[D3] P1 Light of Judgment (Magical Raidwide / Lethal) - Nature's Minne")
            .UseCommand("mit.party.natures_minne")
            .RetryUntilWindowEnd();
    }
}
