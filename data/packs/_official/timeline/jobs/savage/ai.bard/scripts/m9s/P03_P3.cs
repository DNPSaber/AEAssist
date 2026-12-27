using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M9S.Bard;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 97_091, 117_091);

        plan.OnMechanic("p3", "p3_45935_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] 致命的闭幕曲 (魔法全屏/致命) · 行吟90s团减", "[D3] P3 Finale Fatale (Magical Raidwide/Lethal) - Troubadour")
            .UseCommand("mit.party.troubadour")
            .RetryUntilWindowEnd()
            .Confirm("troubadour", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_45938_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] 贪欲无厌 (魔法全屏/高伤) · 行吟90s团减", "[D3] P3 Insatiable Thirst (Magical Raidwide/High) - Troubadour")
            .UseCommand("mit.party.troubadour")
            .RetryUntilWindowEnd()
            .Confirm("troubadour", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_45970_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] 以太流失 (魔法多段/高伤) · 大地神增疗", "[D3] P3 Aetherletting (Magical MultiHit/High, 6 hits) - Nature's Minne")
            .UseCommand("mit.party.natures_minne")
            .RetryUntilWindowEnd()
            .Confirm("natures-minne", timeoutMs: 4000, phaseBound: true);
    }
}
