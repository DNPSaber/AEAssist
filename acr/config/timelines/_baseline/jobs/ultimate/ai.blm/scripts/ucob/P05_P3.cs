using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.BlackMage;

public sealed class P05_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.HoldBurstWindow("p3", 92347, 112517);
        plan.AllowBurstWindow("p3", 121991, 132517);
        plan.AllowBurstWindow("p3", 238260, 245585);

        plan.OnMechanic("p3_9942_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P3 黑炎后十亿核爆（群体致命魔法AOE按目标状态交昏乱）", "P3 Gigaflare (Magical Raidwide / Lethal) - Addle if boss targetable")
            .Run(UseAddleIfTargetable);
        plan.OnMechanic("p3_9941_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 第三次夷为平地（致命死刑开魔罩自保）", "P3 Flatten (Physical Tankbuster / Lethal) - Manaward (personal shield) [tank swap]")
            .UseCommand("mit.self.manaward")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_9942_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P3 群龙后十亿核爆（群体致命魔法AOE按目标状态交昏乱）", "P3 Gigaflare (Magical Raidwide / Lethal) - Addle if boss targetable")
            .Run(UseAddleIfTargetable);
        plan.OnMechanic("p3_9941_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 第四次夷为平地（致命死刑开魔罩自保）", "P3 Flatten (Physical Tankbuster / Lethal) - Manaward (personal shield)")
            .UseCommand("mit.self.manaward")
            .RetryUntilWindowEnd();
    }

    private static void UseAddleIfTargetable(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.HasTargetableEnemy(8168))
        {
            ctx.InvokeCommand("mit.party.addle");
        }
    }
}
