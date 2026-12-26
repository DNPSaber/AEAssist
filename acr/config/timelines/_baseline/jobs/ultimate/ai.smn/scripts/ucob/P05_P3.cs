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

        plan.OnMechanic("p3", "p3_9942_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] P3 十亿核爆（魔法AOE）· 昏乱（Lv8）", "[D4] P3 Gigaflare (Magical AoE) - Addle (Lv8)")
            .Run(TryAddleIfTargetable);

        plan.OnMechanic("p3", "p3_9942_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] P3 十亿核爆（魔法AOE）· 昏乱（Lv8）", "[D4] P3 Gigaflare (Magical AoE) - Addle (Lv8)")
            .Run(TryAddleIfTargetable);

        plan.OnMechanic("p3", "p3_9942_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] P3 十亿核爆（AOE自保）· 守护之光（Lv2）", "[D4] P3 Gigaflare (AoE personal) - Radiant Aegis (Lv2)")
            .UseCommand("mit.self.radiant_aegis")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3", "p3_9912_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] P3 天崩地裂（AOE自保）· 守护之光（Lv2）", "[D4] P3 Heavensfall (AoE personal) - Radiant Aegis (Lv2)")
            .UseCommand("mit.self.radiant_aegis")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3", "p3_9942_4", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] P3 十亿核爆（AOE自保）· 守护之光（Lv2）", "[D4] P3 Gigaflare (AoE personal) - Radiant Aegis (Lv2)")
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
