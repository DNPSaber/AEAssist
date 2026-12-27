using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex74.Dragoon;

public sealed class P04_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 0, 10088);
        plan.AllowBurstWindow("p4", 47703, 55703);

        plan.OnMechanic("p4", "p4_45707_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P4 脱轨捶打 (物理全屏/高伤) · 牵制物理团减", "[D2] P4 Derailment Siege (Physical Raidwide/High) - Feint (Physical, staggered)")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
    }
}
