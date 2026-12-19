using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Machinist;

public sealed class P02_P2Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey DismantleKey = new("dismantle");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.HoldBurstWindow("p2", 0, 3_384);
        plan.AllowBurstWindow("p2", 3_384, 18_384);
        plan.AllowBurstWindow("p2", 123_384, 138_384);

        plan.OnMechanic("p2", "p2_31743_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 攻击 #2（双体阶段平A高压期在目标可选中且就绪时交武装解除）", "P2 Attack (Magical Tankbuster / High) - Dismantle if boss targetable & ready [tank swap, 5 hits]")
            .Run(TryUseDismantle);

        plan.OnMechanic("p2", "p2_31538_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 欧米茄陨石流星（尾段多段机制交策动覆盖宇宙记忆）", "P2 Optimized Meteor (Magical Multi-Hit / Lethal) - Tactician (party mitigation) [finale, 3 hits]")
            .UseCommand("mit.party.tactician")
            .Confirm("tactician", timeoutMs: 4000, phaseBound: true);
    }

    private static void TryUseDismantle(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (FrameQuery.HasAttackableTarget(in frame)
            && FrameQuery.Action(in frame, DismantleKey) is
                { Availability: Availability.Available, IsUnlocked: true, ResolvedId: > 0, IsOffCooldown: true })
        {
            ctx.InvokeCommand("mit.party.dismantle");
        }
    }
}
