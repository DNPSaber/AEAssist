using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Tea.BlackMage;

public sealed class P07_P6Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey AddleKey = new("addle");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p6");

        plan.HoldBurstWindow("p6", 6670, 77913);
        plan.AllowBurstWindow("p6", 77913, 81785);
            plan.AllowBurstWindow("p6", 95967, 97913);
        plan.AllowBurstWindow("p6", 197913, 217913);
        plan.AllowBurstWindow("p6", 317913, 337913);

        plan.OnMechanic("p6_18577_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 第一次诛罚（死刑开魔罩自保）", "P6 Ordained Punishment (Magical Tankbuster / Lethal) - Manaward (personal shield) [tank swap]")
            .UseCommand("mit.self.manaward")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p6_18580_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 第一次株连（群体致命魔法AOE按目标与冷却状态交昏乱）", "P6 Irresistible Grace (Magical Raidwide / Lethal) - Addle if targetable & ready")
            .Poll(TryAddle);
        plan.OnMechanic("p6_18579_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 第三次加重诛罚（死刑开魔罩自保）", "P6 Ordained Capital Punishment (Magical Tankbuster / Lethal) - Manaward (personal shield) [tank swap, 3 hits]")
            .UseCommand("mit.self.manaward")
            .RetryUntilWindowEnd();
    }

    private static bool TryAddle(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (!FrameQuery.TryCurrentEntity(in frame, out var target)
            || target.IsTargetable != true
            || target.IsHostile != true
            || target.IsDead == true
            || FrameQuery.HitboxDistanceYalms(frame.Player, target) is > 25f)
        {
            return false;
        }

        if (FrameQuery.Action(in frame, AddleKey) is not
            {
                Availability: Availability.Available,
                IsUnlocked: true
            } addle
            || (addle.IsUsable != true && (addle.IsOffCooldown != true || addle.IsResourceSufficient == false)))
        {
            return false;
        }

        ctx.InvokeCommand("mit.party.addle");
        return true;
    }
}
