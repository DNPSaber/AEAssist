using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M11S.Bard;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 48_497, 68_497);

        plan.OnMechanic("p2", "p2_46086_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 天顶的主宰（彗星雨段高危全屏AOE交行吟）", "P2 Crown of Arcadia (Physical Raidwide / Lethal) - Troubadour (party mitigation)")
            .UseCommand("mit.party.troubadour")
            .RetryUntilWindowEnd()
            .Confirm("troubadour", timeoutMs: 4000, phaseBound: true);
    }
}
