using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Dancer;

public sealed class P01_P1Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey ImprovisationKey = new("improvisation");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1", "p1-end");

        plan.AllowBurstWindow("p1", 5000, 25000);
        plan.AllowBurstWindow("p1", 65000, 73000);
        plan.HoldBurstWindow("p1-end", 0, 3384);
        plan.AllowBurstWindow("p1-end", 3384, 4586);

        plan.OnMechanic("p1_31503_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P1 大功率波动炮P（Magical/Raidwide/High） · 防守之桑巴 · 远敏90s团减", "[D3] P1 Condensed Wave Cannon Kyrios (Magical Raidwide / High) - Shield Samba - ranged 90s party mit")
            .UseCommand("mit.party.shield_samba")
            .RetryUntilWindowEnd()
            .Confirm("shield-samba", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_31503_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P1 大功率波动炮P（Magical/Raidwide/High） · 即兴表演 · 额外团减/抬血", "[D3] P1 Condensed Wave Cannon Kyrios (Magical Raidwide / High) - Improvisation - extra utility")
            .Run(TryImprovisation);

        plan.OnMechanic("p1_31503_1", TimelineAnchor.Impact, leadMs: 1000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P1 大功率波动炮P（Magical/Raidwide/High） · 治疗华尔兹 · 群抬", "[D3] P1 Condensed Wave Cannon Kyrios (Magical Raidwide / High) - Curing Waltz - party heal")
            .UseCommand("mit.party.curing_waltz")
            .RetryUntilWindowEnd();
    }

    private static void TryImprovisation(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (FrameQuery.ActionReady(in frame, ImprovisationKey))
            ctx.InvokeCommand("mit.party.improvisation");
    }
}
