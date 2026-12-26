using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Bard;

public sealed class P07_P6Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p6");

        plan.AllowBurstWindow("p6", 160_381, 178_147);
        plan.HoldBurstWindow("p6", 241_126, 245_884);

        plan.OnMechanic("p6_32789_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P5-S/O 代码：＊能＊（欧米茄）（Magical/Raidwide/Lethal） · 行吟 · 远敏90s团减", "[D3] P5-S/O Run: ****mi* (Omega Version) (Magical Raidwide / Lethal) - Troubadour - ranged 90s party mit")
            .UseCommand("mit.party.troubadour")
            .RetryUntilWindowEnd()
            .Confirm("troubadour", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_32788_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P5-S/O 代码：＊能＊（西格玛）（Magical/Raidwide/Lethal） · 大地神的抒情恋歌 · 额外团减/抬血", "[D3] P5-S/O Run: ****mi* (Sigma Version) (Magical Raidwide / Lethal) - Nature's Minne - extra utility")
            .UseCommand("mit.party.natures_minne")
            .RetryUntilWindowEnd()
            .Confirm("natures-minne", timeoutMs: 4000, phaseBound: true);

        plan.AtPhaseTime("p6", 33393, windowMs: 1500)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P5-S 能量放出 · 臂之势防击退踩塔", "[D3] P5 Sigma Discharger - Arm's Length anti-KB")
            .UseCommand("util.anti_kb");
    }
}
