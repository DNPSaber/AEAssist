using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M10S.Bard;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5_000, 25_000);

        plan.OnMechanic("p1", "p1_46529_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 空中旋火（连续多段魔法伤害交大地神增疗）", "P1 Alley-oop Inferno (Magical Multi-Hit / Medium) - Nature's Minne (party healing boost) [8 hits]")
            .UseCommand("mit.party.natures_minne")
            .RetryUntilWindowEnd()
            .Confirm("natures-minne", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1", "p1_46538_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 火浪回切（全屏魔法AOE交行吟）", "P1 Cutback Blaze (Magical Raidwide / High) - Troubadour (party mitigation)")
            .UseCommand("mit.party.troubadour")
            .RetryUntilWindowEnd()
            .Confirm("troubadour", timeoutMs: 4000, phaseBound: true);
    }
}
