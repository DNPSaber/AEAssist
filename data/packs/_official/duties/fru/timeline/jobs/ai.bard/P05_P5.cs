using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Fru.Bard;

public sealed class P05_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 0, 10_605);
        plan.AllowBurstWindow("p5", 113_217, 133_217);
        plan.AllowBurstWindow("p5", 233_217, 253_217);
        plan.AllowBurstWindow("p5", 353_217, 363_552);

        plan.OnMechanic("p5_40306_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P5 光尘之剑（Physical/Raidwide/Lethal）· 行吟", "[D3] P5 Fulgent Blade (Physical Raidwide / Lethal) - Troubadour")
            .UseCommand("mit.party.troubadour")
            .RetryUntilWindowEnd()
            .Confirm("troubadour", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_40306_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P5 光尘之剑（Physical/Raidwide/Lethal）· 行吟", "[D3] P5 Fulgent Blade (Physical Raidwide / Lethal) - Troubadour")
            .UseCommand("mit.party.troubadour")
            .RetryUntilWindowEnd()
            .Confirm("troubadour", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_40312_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P5 死亡轮回（Magical/Raidwide/Lethal）· 大地神的抒情恋歌", "[D3] P5 Akh Morn (Magical Raidwide / Lethal) - Nature's Minne")
            .UseCommand("mit.party.natures_minne")
            .RetryUntilWindowEnd()
            .Confirm("natures-minne", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_40306_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P5 光尘之剑（Physical/Raidwide/Lethal）· 行吟", "[D3] P5 Fulgent Blade (Physical Raidwide / Lethal) - Troubadour")
            .UseCommand("mit.party.troubadour")
            .RetryUntilWindowEnd()
            .Confirm("troubadour", timeoutMs: 4000, phaseBound: true);
    }
}
