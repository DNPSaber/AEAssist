using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Machinist;

public sealed class P04_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4", "p4-end");

        plan.HoldBurstWindow("p4", 0, 446);
        plan.AllowBurstWindow("p4", 446, 15_446);

        plan.OnMechanic("p4", "p4_25316_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 纯洁心灵（光翼后致命全屏AOE交策动）", "P4 Pure of Heart (Magical Raidwide / Lethal) - Tactician (party mitigation)")
            .UseCommand("mit.party.tactician")
            .Confirm("tactician", timeoutMs: 4000, phaseBound: true);
    }
}
