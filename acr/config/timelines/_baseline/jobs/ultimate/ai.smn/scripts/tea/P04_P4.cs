using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Tea.Summoner;

public sealed class P04_P4Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey AddleKey = new("addle");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.HoldBurstWindow("p4", 8833, 68430);
        plan.AllowBurstWindow("p4", 68430, 86430);

        plan.OnMechanic("p4_19072_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P4 神罚射线（落地致命点名及圣炎前开守护之光）", "P4 Chastening Heat (Magical Tankbuster / Lethal) - Radiant Aegis (personal shield) [post-retarget]")
            .UseCommand("mit.self.radiant_aegis");

        plan.OnMechanic("p4_18517_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P4 激光战轮（次元断绝击退前开沉稳咏唱）", "P4 Eye of the Chakram (Physical Knockback / Medium) - Surecast (knockback immunity)")
            .UseCommand("util.anti_kb");

        plan.OnMechanic("p4_18812_5", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P4 二连百万神圣前开守护之光覆盖两段全屏AOE", "P4 Attack (Physical Tankbuster / Low) - Radiant Aegis (personal shield)")
            .UseCommand("mit.self.radiant_aegis");

        plan.OnMechanic("p4_19075_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 百万神圣（二连致命全屏AOE就绪且可选中时交昏乱）", "P4 Mega Holy (Magical Raidwide / Lethal) - Addle if targetable & ready")
            .Run(TryAddleIfReady);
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
