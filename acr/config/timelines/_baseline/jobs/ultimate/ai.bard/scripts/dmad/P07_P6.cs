using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dmad.Bard;

public sealed class P07_P6Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p6");

        plan.AllowBurstWindow("p6", 10_607, 17_636);
        plan.AllowBurstWindow("p6", 130_607, 150_607);
        plan.AllowBurstWindow("p6", 250_607, 268_472);

        plan.OnMechanic("p6_47926_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P6 究极连发 #2（Magical/Raidwide/Lethal）· 行吟 · 90s团减", "[D3] P6 Ultima Spam #2 (47926) (Magical Raidwide / Lethal) - Troubadour - 90s party mit")
            .UseCommand("mit.party.troubadour")
            .RetryUntilWindowEnd()
            .Confirm("troubadour", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_47926_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P6 究极连发 #4（Magical/Raidwide/Lethal）· 大地神的抒情恋歌", "[D3] P6 Ultima Spam #4 (47926) (Magical Raidwide / Lethal) - Nature's Minne")
            .UseCommand("mit.party.natures_minne")
            .RetryUntilWindowEnd();
    }
}
