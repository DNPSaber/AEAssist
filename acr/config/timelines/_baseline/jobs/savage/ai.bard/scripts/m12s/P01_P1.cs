using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M12S.Bard;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5_000, 25_000);
        plan.AllowBurstWindow("p1", 125_000, 145_000);

        plan.OnMechanic("p1", "p1_46295_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 补天之手（开场高危全屏AOE交行吟）", "P1 The Fixer (Magical Raidwide / Lethal) - Troubadour (party mitigation) [opener]")
            .UseCommand("mit.party.troubadour")
            .RetryUntilWindowEnd()
            .Confirm("troubadour", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1", "p1_46254_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 细胞轰炸（高危全屏魔法AOE交大地神增疗）", "P1 Fourth-wall Fusion (Magical Raidwide / Lethal) - Nature's Minne (party healing boost)")
            .UseCommand("mit.party.natures_minne")
            .RetryUntilWindowEnd()
            .Confirm("natures-minne", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1", "p1_46295_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 补天之手（中段高危全屏AOE交行吟）", "P1 The Fixer (Magical Raidwide / Lethal) - Troubadour (party mitigation)")
            .UseCommand("mit.party.troubadour")
            .RetryUntilWindowEnd()
            .Confirm("troubadour", timeoutMs: 4000, phaseBound: true);
    }
}
