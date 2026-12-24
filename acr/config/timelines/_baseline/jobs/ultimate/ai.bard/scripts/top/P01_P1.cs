using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Bard;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1", "p1-end");

        plan.AllowBurstWindow("p1", 5_000, 25_000);
        plan.HoldBurstWindow("p1-end", 0, 3_384);
        plan.AllowBurstWindow("p1-end", 3_384, 4_586);

        plan.OnMechanic("p1_31503_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 大功率波动炮P（全屏全塔前高伤AOE交行吟）", "P1 Condensed Wave Cannon Kyrios (Magical Raidwide / High) - Troubadour (party mitigation) [2 hits]")
            .UseCommand("mit.party.troubadour")
            .RetryUntilWindowEnd()
            .Confirm("troubadour", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_31505_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 波动炮P #2（尾段连续分摊掉血交大地神增疗）", "P1 Wave Cannon Kyrios (Magical Multi-Hit / Medium) - Nature's Minne (party healing boost) [finale, 3 hits]")
            .UseCommand("mit.party.natures_minne")
            .RetryUntilWindowEnd()
            .Confirm("natures-minne", timeoutMs: 4000, phaseBound: true);
    }
}
