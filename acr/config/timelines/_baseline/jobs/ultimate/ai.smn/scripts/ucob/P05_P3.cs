using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.Summoner;

public sealed class P05_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 32347, 40347);
        plan.AllowBurstWindow("p3", 92347, 100976);
        plan.AllowBurstWindow("p3", 212347, 218923);

        plan.OnMechanic("p3_9919_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P3 黑炎三重奏超新星（百万/十亿核爆前开守护之光）", "P3 Hypernova (Magical Tankbuster / Low) - Radiant Aegis (personal shield) [4 hits]")
            .UseCommand("mit.self.radiant_aegis")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3_9942_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 十亿核爆（进军后落地致命AOE可选中时交昏乱）", "P3 Gigaflare (Magical Raidwide / Lethal) - Addle if boss targetable [post-retarget]")
            .Run(TryAddleIfTargetable);

        plan.OnMechanic("p3_9912_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P3 天崩地裂（天地三重奏致命AOE交守护之光）", "P3 Heavensfall (Magical Raidwide / Lethal) - Radiant Aegis (personal shield)")
            .UseCommand("mit.self.radiant_aegis")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3_9942_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 十亿核爆（天地后落地致命AOE可选中时交昏乱）", "P3 Gigaflare (Magical Raidwide / Lethal) - Addle if boss targetable [post-retarget]")
            .Run(TryAddleIfTargetable);

        plan.OnMechanic("p3_9942_4", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P3 十亿核爆（群龙前最终致命AOE交守护之光）", "P3 Gigaflare (Magical Raidwide / Lethal) - Radiant Aegis (personal shield) [2 hits]")
            .UseCommand("mit.self.radiant_aegis")
            .RetryUntilWindowEnd();
    }

    private static void TryAddleIfTargetable(in CombatFrame frame, ITimelineJobContext ctx)
    {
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
