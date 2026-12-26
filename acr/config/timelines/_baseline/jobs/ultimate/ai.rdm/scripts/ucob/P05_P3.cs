using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.RedMage;

public sealed class P05_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 32347, 40347);
        plan.HoldBurstWindow("p3", 92347, 112517);
        plan.AllowBurstWindow("p3", 121991, 132517);
        plan.AllowBurstWindow("p3", 212347, 218923);
        plan.AllowBurstWindow("p3", 238260, 245585);

        plan.OnMechanic("p3", "p3_9942_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] P3 十亿核爆（魔法AOE）· 昏乱（Lv8）", "[D4] P3 Gigaflare (Magical AoE) - Addle (Lv8)")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd()
            .Confirm("addle", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_9942_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] P3 十亿核爆（魔法AOE）· 昏乱（Lv8）", "[D4] P3 Gigaflare (Magical AoE) - Addle (Lv8)")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd()
            .Confirm("addle", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_9942_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] P3 十亿核爆（魔法AOE）· 抗死（Lv86+，70级同步不可用）", "[D4] P3 Gigaflare (Magical AoE) - Magick Barrier (Lv86+)")
            .UseCommand("mit.party.magick_barrier")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3", "p3_9942_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] P3 十亿核爆（魔法AOE）· 抗死（Lv86+，70级同步不可用）", "[D4] P3 Gigaflare (Magical AoE) - Magick Barrier (Lv86+)")
            .UseCommand("mit.party.magick_barrier")
            .RetryUntilWindowEnd();
    }
}
