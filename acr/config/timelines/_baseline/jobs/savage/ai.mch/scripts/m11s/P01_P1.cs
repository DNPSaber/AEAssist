using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M11S.Machinist;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5_000, 20_000);


        plan.OnMechanic("p1_46086_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 天顶的主宰 — 致命物理全团，提前 3s 策动减伤", "P1 Crown of Arcadia (Physical Raidwide / Lethal) - Tactician (party mitigation)")
            .UseCommand("mit.party.tactician")
            .RetryUntilWindowEnd()
            .Confirm("tactician", timeoutMs: 4000, phaseBound: true);
    }
}
