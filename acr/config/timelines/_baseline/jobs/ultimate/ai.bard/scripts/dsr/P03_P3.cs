using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Bard;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.HoldBurstWindow("p3", 64_618, 84_311);

        plan.OnMechanic("p3_26810_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 苦闷怒嚎（龙眼开场高伤AOE交行吟）", "P3 Resentment (Magical Raidwide / High) - Troubadour (party mitigation) [opener]")
            .UseCommand("mit.party.troubadour")
            .RetryUntilWindowEnd()
            .Confirm("troubadour", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_26817_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 核爆灾祸（撞球连续高伤交大地神增疗）", "P3 Flare Nova (Magical Multi-Hit / High) - Nature's Minne (party healing boost) [3 hits]")
            .UseCommand("mit.party.natures_minne")
            .RetryUntilWindowEnd()
            .Confirm("natures-minne", timeoutMs: 4000, phaseBound: true);
    }
}
