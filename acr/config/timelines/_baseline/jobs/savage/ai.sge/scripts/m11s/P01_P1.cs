using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M11S.Sage;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 25000);

        plan.OnMechanic("p1_46086_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("天顶的主宰 (Raidwide/Lethal) · 坚角清汁强力群减", "P1 Crown of Arcadia (Physical Raidwide / Lethal) - Kerachole (party 10% mitigation & regen)")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1_46107_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("重打击连击 (Raidwide/High) · 坚角清汁同时覆盖后续重斩波", "P1 Heavy Weight (Physical Raidwide / High) - Kerachole (party 10% mitigation & regen)")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
    }
}
