using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Dancer;

public sealed class P02_P2Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey ImprovisationKey = new("improvisation");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.HoldBurstWindow("p2", 0, 3384);
        plan.AllowBurstWindow("p2", 3384, 23384);
        plan.AllowBurstWindow("p2", 123384, 139313);

        plan.OnMechanic("p2_31538_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P2 欧米茄陨石流星（Magical/MultiHit/Lethal） · 防守之桑巴 · 远敏90s团减", "[D3] P2 Optimized Meteor (Magical MultiHit / Lethal) - Shield Samba - ranged 90s party mit")
            .UseCommand("mit.party.shield_samba")
            .RetryUntilWindowEnd()
            .Confirm("shield-samba", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_31524_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P2 宇宙记忆（Magical/Raidwide/Lethal） · 即兴表演 · 额外团减/抬血", "[D3] P2 Cosmo Memory (Magical Raidwide / Lethal) - Improvisation - extra utility")
            .Run(TryImprovisation);

        plan.OnMechanic("p2_31538_1", TimelineAnchor.Impact, leadMs: 1000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P2 欧米茄陨石流星（Magical/MultiHit/Lethal） · 治疗华尔兹 · 群抬", "[D3] P2 Optimized Meteor (Magical MultiHit / Lethal) - Curing Waltz - party heal")
            .UseCommand("mit.party.curing_waltz")
            .RetryUntilWindowEnd();
    }

    private static void TryImprovisation(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (FrameQuery.ActionReady(in frame, ImprovisationKey))
            ctx.InvokeCommand("mit.party.improvisation");
    }
}
