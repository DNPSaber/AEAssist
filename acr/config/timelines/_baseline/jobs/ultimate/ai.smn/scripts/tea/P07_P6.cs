using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Tea.Summoner;

public sealed class P07_P6Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey AddleKey = new("addle");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p6");

        plan.HoldBurstWindow("p6", 6670, 77913);
        plan.AllowBurstWindow("p6", 77913, 81785);
        plan.AllowBurstWindow("p6", 134579, 142579);
        plan.AllowBurstWindow("p6", 197913, 215913);
        plan.AllowBurstWindow("p6", 317913, 335913);
        plan.AllowBurstWindow("p6", 374579, 382579);

        plan.OnMechanic("p6_18577_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P6 诛罚（未来观测α后高伤死刑点名交守护之光）", "P6 Ordained Punishment (Magical Tankbuster / Lethal) - Radiant Aegis (personal shield) [tank swap]")
            .UseCommand("mit.self.radiant_aegis")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p6_18579_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P6 加重诛罚（未来观测β后致命死刑交守护之光）", "P6 Ordained Capital Punishment (Magical Tankbuster / Lethal) - Radiant Aegis (personal shield) [tank swap, 3 hits]")
            .UseCommand("mit.self.radiant_aegis")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p6_18580_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 株连（圣灵分摊致命全屏AOE就绪且可选中时交昏乱）", "P6 Irresistible Grace (Magical Raidwide / Lethal) - Addle if targetable & ready")
            .Run(TryAddleIfReady);

        plan.OnMechanic("p6_18580_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P6 株连（狂暴前第二轮圣灵分摊致命AOE交守护之光）", "P6 Irresistible Grace (Magical Raidwide / Lethal) - Radiant Aegis (personal shield)")
            .UseCommand("mit.self.radiant_aegis")
            .RetryUntilWindowEnd();
    }

    private static void TryAddleIfReady(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (FrameQuery.Action(in frame, AddleKey) is not
            { Availability: Availability.Available, IsUnlocked: true, IsOffCooldown: true })
        {
            return;
        }

        if (frame.CurrentTarget.ObjectId is not { } targetId)
            return;

        var entities = frame.Entities.Span;
        for (var i = 0; i < entities.Length; i++)
        {
            ref readonly var entity = ref entities[i];
            if (entity.ObjectId == targetId)
            {
                if (entity is { IsTargetable: true, IsHostile: true, IsDead: not true })
                    ctx.InvokeCommand("mit.party.addle");
                return;
            }
        }
    }
}
