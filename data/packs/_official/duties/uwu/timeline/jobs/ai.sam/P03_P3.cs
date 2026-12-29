using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Samurai;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.HoldBurstWindow("p3", 31_699, 44_024);
        plan.AllowBurstWindow("p3", 44_024, 59_024);
        plan.AllowBurstWindow("p3", 70_830, 78_830);
        plan.AllowBurstWindow("p3", 130_830, 138_492);

        plan.OnMechanic("p3_11106_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] 碎岩 · 牵制（物理死刑）", "[D1] Rock Buster - Feint (Physical TB)")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_11106_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] 碎岩 · 牵制（物理死刑）", "[D2] Rock Buster - Feint (Physical TB)")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_11152_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("[D1/D2] 大地之怒 · 天眼通/心眼（就绪兜底, AOE自保）(Lv82+)", "[D1/D2] Earthen Fury - Tengentsu fallback if ready (AoE only, Lv82+)")
            .Run(TryTengentsuFallback);
    }

    private static void TryTengentsuFallback(in CombatFrame frame, ITimelineJobContext ctx)
    {
        ctx.InvokeCommand("mit.self.tengentsu");
    }
}
