using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Dancer;

public sealed class P07_P6Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey ImprovisationKey = new("improvisation");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p6");

        plan.AllowBurstWindow("p6", 160381, 178147);
        plan.HoldBurstWindow("p6", 241126, 245884);

        plan.OnMechanic("p6_32789_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P5-S/O 代码：＊能＊（欧米茄）（Magical/Raidwide/Lethal） · 防守之桑巴 · 远敏90s团减", "[D3] P5-S/O Run: ****mi* (Omega Version) (Magical Raidwide / Lethal) - Shield Samba - ranged 90s party mit")
            .UseCommand("mit.party.shield_samba")
            .RetryUntilWindowEnd()
            .Confirm("shield-samba", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_32788_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P5-S/O 代码：＊能＊（西格玛）（Magical/Raidwide/Lethal） · 即兴表演 · 额外团减/抬血", "[D3] P5-S/O Run: ****mi* (Sigma Version) (Magical Raidwide / Lethal) - Improvisation - extra utility")
            .Run(TryImprovisation);

        plan.OnMechanic("p6_32788_1", TimelineAnchor.Impact, leadMs: 1000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P5-S/O 代码：＊能＊（西格玛）（Magical/Raidwide/Lethal） · 治疗华尔兹 · 群抬", "[D3] P5-S/O Run: ****mi* (Sigma Version) (Magical Raidwide / Lethal) - Curing Waltz - party heal")
            .UseCommand("mit.party.curing_waltz")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p6_32789_1", TimelineAnchor.Impact, leadMs: 1000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P5-S/O 代码：＊能＊（欧米茄）（Magical/Raidwide/Lethal） · 治疗华尔兹 · 群抬", "[D3] P5-S/O Run: ****mi* (Omega Version) (Magical Raidwide / Lethal) - Curing Waltz - party heal")
            .UseCommand("mit.party.curing_waltz")
            .RetryUntilWindowEnd();

        plan.AtPhaseTime("p6", 33393, windowMs: 1500)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P5-S 能量放出 · 臂之势防击退踩塔", "[D3] P5 Sigma Discharger - Arm's Length anti-KB")
            .UseCommand("util.anti_kb");
    }

    private static void TryImprovisation(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (FrameQuery.ActionReady(in frame, ImprovisationKey))
            ctx.InvokeCommand("mit.party.improvisation");
    }
}
