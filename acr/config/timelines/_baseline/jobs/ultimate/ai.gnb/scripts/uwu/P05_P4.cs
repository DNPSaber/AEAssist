using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Gunbreaker;

public sealed class P05_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.HoldBurstWindow("p4", 25_384, 45_521);
        plan.AllowBurstWindow("p4", 45_521, 58_741);

        plan.OnMechanic("p4", "p4_11147_1", TimelineAnchor.Impact, leadMs: 11_000, windowMs: 2000)
            .Note("P4 究极（转场不可选中前先开光之心覆盖究极判定）", "P4 Ultima (Magical Raidwide / Lethal) - Heart of Light (party magic mitigation) [intermission]")
            .UseCommand("mit.party.heart_of_light")
            .Confirm("heart-of-light", timeoutMs: 4000, phaseBound: true);
    }
}
