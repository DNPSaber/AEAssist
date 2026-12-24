using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M9S.Bard;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 97_091, 117_091);

        plan.OnMechanic("p3", "p3_45935_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 致命的闭幕曲（高危全屏AOE交行吟）", "P3 Finale Fatale (Magical Raidwide / Lethal) - Troubadour (party mitigation)")
            .UseCommand("mit.party.troubadour")
            .RetryUntilWindowEnd()
            .Confirm("troubadour", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_45970_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 以太流失（连续多段魔法伤害交大地神增疗）", "P3 Aetherletting (Magical Multi-Hit / High) - Nature's Minne (party healing boost) [6 hits]")
            .UseCommand("mit.party.natures_minne")
            .RetryUntilWindowEnd()
            .Confirm("natures-minne", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_45938_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 贪欲无厌（全屏魔法AOE交行吟）", "P3 Insatiable Thirst (Magical Raidwide / High) - Troubadour (party mitigation)")
            .UseCommand("mit.party.troubadour")
            .RetryUntilWindowEnd()
            .Confirm("troubadour", timeoutMs: 4000, phaseBound: true);
    }
}
