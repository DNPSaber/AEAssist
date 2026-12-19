using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Sage;

public sealed class P05_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.HoldBurstWindow("p4", 25384, 45521);
        plan.AllowBurstWindow("p4", 45521, 58741);

        plan.OnMechanic("p4_11147_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 究极（转场究极致命AOE交坚角清汁）", "P4 Ultima (Magical Raidwide / Lethal) - Kerachole (party 10% mitigation & regen) [intermission]")
            .UseCommand("mit.party.kerachole");
    }
}
