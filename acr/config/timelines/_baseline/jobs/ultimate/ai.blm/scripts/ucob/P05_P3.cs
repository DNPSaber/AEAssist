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

        plan.OnMechanic("p3", "p3_9942_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] P3 十亿核爆（魔法AOE）· 昏乱（Lv8）", "[D4] P3 Gigaflare (Magical AoE) - Addle (Lv8)")
            .Run(UseAddleIfTargetable);

        plan.OnMechanic("p3", "p3_9942_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] P3 十亿核爆（魔法AOE）· 昏乱（Lv8）", "[D4] P3 Gigaflare (Magical AoE) - Addle (Lv8)")
            .Run(UseAddleIfTargetable);

        plan.OnMechanic("p3", "p3_9942_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] P3 十亿核爆（AOE自保）· 魔罩（Lv30）", "[D4] P3 Gigaflare (AoE personal) - Manaward (Lv30)")
            .UseCommand("mit.self.manaward")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3", "p3_9942_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] P3 十亿核爆（AOE自保）· 魔罩（Lv30）", "[D4] P3 Gigaflare (AoE personal) - Manaward (Lv30)")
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
