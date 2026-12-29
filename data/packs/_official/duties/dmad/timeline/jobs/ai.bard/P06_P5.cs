using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dmad.Bard;

public sealed class P06_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5", "p5-end");

        plan.HoldBurstWindow("p5", 7_974, 17_605);
        plan.AllowBurstWindow("p5", 17_605, 37_605);

        plan.OnMechanic("p5_49738_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P5 扑腾腾究极（Magical/Raidwide/Lethal）· 大地神的抒情恋歌", "[D3] P5 Ultima Upsurge (Magical Raidwide / Lethal) - Nature's Minne")
            .UseCommand("mit.party.natures_minne")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p5_49738_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P5 扑腾腾究极（Magical/Raidwide/Lethal）· 行吟 · 90s团减", "[D3] P5 Ultima Upsurge (Magical Raidwide / Lethal) - Troubadour - 90s party mit")
            .UseCommand("mit.party.troubadour")
            .RetryUntilWindowEnd()
            .Confirm("troubadour", timeoutMs: 4000, phaseBound: true);
    }
}
