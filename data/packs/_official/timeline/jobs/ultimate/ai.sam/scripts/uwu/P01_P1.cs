using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Samurai;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1", "wind-end");

        plan.AllowBurstWindow("p1", 5_000, 20_000);
        plan.HoldBurstWindow("p1", 125_000, 132_344);
        plan.HoldBurstWindow("wind-end", 0, 6_331);

        plan.OnMechanic("p1_11088_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] 下行突风 · 牵制（物理死刑）", "[D1] Downburst - Feint (Physical TB)")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_11088_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] 下行突风 · 牵制（物理死刑）", "[D2] Downburst - Feint (Physical TB)")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_11074_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("[D1/D2] 寒风之歌 · 天眼通/心眼（就绪兜底, AOE自保）(Lv82+)", "[D1/D2] Mistral Song - Tengentsu fallback if ready (AoE only, Lv82+)")
            .Run(TryTengentsuFallback);
        plan.OnMechanic("p1_11093_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("[D1/D2] 大气爆发 · 天眼通/心眼（就绪兜底, AOE自保）(Lv82+)", "[D1/D2] Aerial Blast - Tengentsu fallback if ready (AoE only, Lv82+)")
            .Run(TryTengentsuFallback);
    }

    private static void TryTengentsuFallback(in CombatFrame frame, ITimelineJobContext ctx)
    {
        ctx.InvokeCommand("mit.self.tengentsu");
    }
}
