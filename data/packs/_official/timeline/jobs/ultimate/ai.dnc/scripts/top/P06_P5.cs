using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Dancer;

public sealed class P06_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 19301, 24605);

        plan.OnMechanic("p5_31624_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P5-D 代码：＊能＊（德尔塔）（Magical/Raidwide/Lethal） · 防守之桑巴 · 远敏90s团减", "[D3] P5-D Run: ****mi* (Delta Version) (Magical Raidwide / Lethal) - Shield Samba - ranged 90s party mit")
            .UseCommand("mit.party.shield_samba")
            .RetryUntilWindowEnd()
            .Confirm("shield-samba", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_31624_1", TimelineAnchor.Impact, leadMs: 1000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P5-D 代码：＊能＊（德尔塔）（Magical/Raidwide/Lethal） · 治疗华尔兹 · 群抬", "[D3] P5-D Run: ****mi* (Delta Version) (Magical Raidwide / Lethal) - Curing Waltz - party heal")
            .UseCommand("mit.party.curing_waltz")
            .RetryUntilWindowEnd();
    }
}
