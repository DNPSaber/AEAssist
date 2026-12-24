using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Tea.Pictomancer;

public sealed class P07_P6Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p6");

        plan.HoldBurstWindow("p6", 6670, 77913);
        plan.AllowBurstWindow("p6", 77913, 81785);
            plan.AllowBurstWindow("p6", 95967, 97913);
        plan.AllowBurstWindow("p6", 134579, 142579);
        plan.AllowBurstWindow("p6", 197913, 217913);
        plan.AllowBurstWindow("p6", 317913, 337913);
        plan.AllowBurstWindow("p6", 374579, 382579);

        plan.OnMechanic("p6_18530_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 未来观测β 连带神判（不可选中高伤AOE，交坦培拉扩散团盾）", "P6 Plaint of Solidarity (Magical Raidwide / High) - Tempera Grassa (party shield)")
            .UseCommand("mit.party.tempera_grassa")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p6_18580_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 株连#1（全团致命魔法分摊，目标可选中且就绪时交昏乱）", "P6 Irresistible Grace (Magical Raidwide / Lethal) - Addle if targetable & ready")
            .Poll(TryCastAddle);
    }

    private static bool TryCastAddle(in CombatFrame frame, ITimelineJobContext context)
    {
        if (!FrameQuery.TryCurrentEntity(in frame, out var target)
            || target.IsTargetable != true
            || target.IsHostile != true
            || target.IsDead == true)
        {
            return false;
        }

        if (FrameQuery.Action(in frame, new ActionCatalogKey("addle")) is not
            {
                Availability: Availability.Available,
                IsUnlocked: true,
                IsOffCooldown: true
            })
        {
            return false;
        }

        context.InvokeCommand("mit.party.addle");
        return true;
    }
}
