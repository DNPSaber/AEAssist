using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Dancer;

public sealed class P04_P3Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey ImprovisationKey = new("improvisation");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3", "p3-end");

        plan.AllowBurstWindow("p3", 0, 4071);
        plan.AllowBurstWindow("p3", 41977, 49977);
        plan.AllowBurstWindow("p3", 104071, 124071);

        plan.OnMechanic("p3_31588_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P3 严重错误（Magical/Raidwide/Lethal） · 防守之桑巴 · 远敏90s团减", "[D3] P3 Critical Error (Magical Raidwide / Lethal) - Shield Samba - ranged 90s party mit")
            .UseCommand("mit.party.shield_samba")
            .RetryUntilWindowEnd()
            .Confirm("shield-samba", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_31588_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P3 严重错误（Magical/Raidwide/Lethal） · 即兴表演 · 额外团减/抬血", "[D3] P3 Critical Error (Magical Raidwide / Lethal) - Improvisation - extra utility")
            .Run(TryImprovisation);

        plan.OnMechanic("p3_31588_1", TimelineAnchor.Impact, leadMs: 1000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P3 严重错误（Magical/Raidwide/Lethal） · 治疗华尔兹 · 群抬", "[D3] P3 Critical Error (Magical Raidwide / Lethal) - Curing Waltz - party heal")
            .UseCommand("mit.party.curing_waltz")
            .RetryUntilWindowEnd();
    }

    private static void TryImprovisation(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (FrameQuery.ActionReady(in frame, ImprovisationKey))
            ctx.InvokeCommand("mit.party.improvisation");
    }
}
