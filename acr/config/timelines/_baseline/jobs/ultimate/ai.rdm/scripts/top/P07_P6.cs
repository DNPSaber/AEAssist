using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.RedMage;

public sealed class P07_P6Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p6");

        plan.AllowBurstWindow("p6", 160381, 178147);
        plan.HoldBurstWindow("p6", 241126, 245884);

        plan.OnMechanic("p6_32789_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] P5-S/O 代码：＊能＊（欧米茄）（Magical/Raidwide/Lethal） · 昏乱(魔法) · 法系90s团减", "[D4] P5-S/O Run: ****mi* (Omega Version) (Magical Raidwide / Lethal) - Addle (Magical) - caster 90s party mit")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd()
            .Confirm("addle", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_32788_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] P5-S/O 代码：＊能＊（西格玛）（Magical/Raidwide/Lethal） · 抗魔领域(魔法)", "[D4] P5-S/O Run: ****mi* (Sigma Version) (Magical Raidwide / Lethal) - Magick Barrier (Magical)")
            .UseCommand("mit.party.magick_barrier")
            .RetryUntilWindowEnd()
            .Confirm("magick-barrier", timeoutMs: 4000, phaseBound: true);

        plan.AtPhaseTime("p6", 33393, windowMs: 1500)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] P5-S 能量放出 · 沉稳咏唱防击退踩塔", "[D4] P5 Sigma Discharger - Surecast anti-KB")
            .UseCommand("util.anti_kb");
    }
}
