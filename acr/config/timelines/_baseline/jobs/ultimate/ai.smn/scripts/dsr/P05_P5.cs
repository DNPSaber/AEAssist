using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Summoner;

public sealed class P05_P5Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey AddleKey = new("addle");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 82362, 92170);

        plan.OnMechanic("p5_27530_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P5 螺旋枪（风枪致命穿线点名交守护之光）", "P5 Spiral Pierce (Magical Tankbuster / Lethal) - Radiant Aegis (personal shield) [2 hits]")
            .UseCommand("mit.self.radiant_aegis");

        plan.OnMechanic("p5_25542_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 古代爆震（死刻落地致命AOE就绪且可选中时交昏乱）", "P5 Ancient Quaga (Magical Raidwide / Lethal) - Addle if targetable & ready [post-retarget]")
            .Run(TryAddleIfReady);

        plan.OnMechanic("p5_25531_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P5 攻击（高伤死刑交守护之光）", "P5 attack (Physical Tankbuster / High) - Radiant Aegis (personal shield) [tank swap]")
            .UseCommand("mit.self.radiant_aegis");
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
