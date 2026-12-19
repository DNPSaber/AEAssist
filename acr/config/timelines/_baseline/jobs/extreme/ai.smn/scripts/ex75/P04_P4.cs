using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex75.Summoner;

public sealed class P04_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 50030, 68030);

        plan.OnMechanic("p4_49937_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("攻击 (死刑/中伤魔法) - 守护之光", "P4 Attack (Magical Tankbuster / Medium) - Radiant Aegis (personal shield) [2 hits]")
            .UseCommand("mit.self.radiant_aegis")
            .Confirm("radiant-aegis", timeoutMs: 4000, phaseBound: true);
    }
}
