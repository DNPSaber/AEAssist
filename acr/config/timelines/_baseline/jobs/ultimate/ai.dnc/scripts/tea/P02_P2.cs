using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Tea.Dancer;

public sealed class P02_P2Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey ImprovisationKey = new("improvisation");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 32805, 40805);
        plan.AllowBurstWindow("p2", 92805, 112805);

        plan.OnMechanic("p2_18487_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P2 光子炮（Magical/MultiHit/Lethal）· 治疗之华尔兹", "[D3] P2 Photon (Magical MultiHit / Lethal) - Curing Waltz")
            .UseCommand("mit.party.curing_waltz")
            .RetryUntilWindowEnd()
            .Confirm("curing-waltz", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_18882_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P2 龙卷风（Magical/Raidwide/High）· 防守之桑巴 · 远敏90s团减", "[D3] P2 Whirlwind (Magical Raidwide / High) - Shield Samba - ranged 90s party mit")
            .UseCommand("mit.party.shield_samba")
            .RetryUntilWindowEnd()
            .Confirm("shield-samba", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_18882_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P2 龙卷风（Magical/Raidwide/High）· 即兴表演", "[D3] P2 Whirlwind (Magical Raidwide / High) - Improvisation")
            .Run(TryImprovisation);

        plan.OnMechanic("p2_18882_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P2 龙卷风（Magical/Raidwide/High）· 治疗之华尔兹", "[D3] P2 Whirlwind (Magical Raidwide / High) - Curing Waltz")
            .UseCommand("mit.party.curing_waltz")
            .RetryUntilWindowEnd()
            .Confirm("curing-waltz", timeoutMs: 4000, phaseBound: true);
    }

    private static void TryImprovisation(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (FrameQuery.ActionReady(in frame, ImprovisationKey))
            ctx.InvokeCommand("mit.party.improvisation");
    }
}
