using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M11S.Bard;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5_000, 25_000);

        plan.OnMechanic("p1", "p1_46086_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 天顶的主宰（开场高危全屏AOE交行吟）", "P1 Crown of Arcadia (Physical Raidwide / Lethal) - Troubadour (party mitigation) [opener]")
            .UseCommand("mit.party.troubadour")
            .RetryUntilWindowEnd()
            .Confirm("troubadour", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1", "p1_46107_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 重打击（连携重斩波全屏AOE交大地神增疗）", "P1 Heavy Weight (Physical Raidwide / High) - Nature's Minne (party healing boost)")
            .UseCommand("mit.party.natures_minne")
            .RetryUntilWindowEnd()
            .Confirm("natures-minne", timeoutMs: 4000, phaseBound: true);
    }
}
