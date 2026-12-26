using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Bard;

public sealed class P08_P7Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p7");

        plan.HoldBurstWindow("p7", 0, 58_324);
        plan.AllowBurstWindow("p7", 58_324, 78_324);
        plan.AllowBurstWindow("p7", 178_324, 198_324);
        plan.AllowBurstWindow("p7", 298_324, 318_324);

        plan.OnMechanic("p7_31649_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P6 宇宙记忆（Magical/Raidwide/Lethal） · 行吟 · 远敏90s团减", "[D3] P6 Cosmo Memory (Magical Raidwide / Lethal) - Troubadour - ranged 90s party mit")
            .UseCommand("mit.party.troubadour")
            .RetryUntilWindowEnd()
            .Confirm("troubadour", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_31658_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P6 波动炮（Magical/Raidwide/Lethal） · 行吟 · 远敏90s团减", "[D3] P6 Wave Cannon (Magical Raidwide / Lethal) - Troubadour - ranged 90s party mit")
            .UseCommand("mit.party.troubadour")
            .RetryUntilWindowEnd()
            .Confirm("troubadour", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_31670_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P6 魔数（Magical/Raidwide/Lethal） · 行吟 · 远敏90s团减", "[D3] P6 Magic Number (Magical Raidwide / Lethal) - Troubadour - ranged 90s party mit")
            .UseCommand("mit.party.troubadour")
            .RetryUntilWindowEnd()
            .Confirm("troubadour", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_31649_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P6 宇宙记忆（Magical/Raidwide/Lethal） · 大地神的抒情恋歌 · 额外团减/抬血", "[D3] P6 Cosmo Memory (Magical Raidwide / Lethal) - Nature's Minne - extra utility")
            .UseCommand("mit.party.natures_minne")
            .RetryUntilWindowEnd()
            .Confirm("natures-minne", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_31656_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P6 宇宙龙炎（Magical/Raidwide/Lethal） · 大地神的抒情恋歌 · 额外团减/抬血", "[D3] P6 Cosmo Dive (Magical Raidwide / Lethal) - Nature's Minne - extra utility")
            .UseCommand("mit.party.natures_minne")
            .RetryUntilWindowEnd()
            .Confirm("natures-minne", timeoutMs: 4000, phaseBound: true);
    }
}
