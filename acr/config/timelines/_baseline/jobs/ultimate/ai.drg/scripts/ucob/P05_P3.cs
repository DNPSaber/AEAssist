using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.Dragoon;

public sealed class P05_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 32347, 40347);
        plan.HoldBurstWindow("p3", 92347, 112517);
        plan.AllowBurstWindow("p3", 121991, 132517);
        plan.AllowBurstWindow("p3", 212347, 218923);
        plan.AllowBurstWindow("p3", 238260, 245585);

        plan.OnMechanic("p3_9941_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 夷为平地（进军前致命物理死刑交牵制）", "P3 Flatten (Physical Tankbuster / Lethal) - Feint (party physical mitigation) [tank swap]")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_9941_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 夷为平地（厄运后致命物理死刑交牵制）", "P3 Flatten (Physical Tankbuster / Lethal) - Feint (party physical mitigation) [tank swap]")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_9941_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 夷为平地（连击后致命物理死刑交牵制）", "P3 Flatten (Physical Tankbuster / Lethal) - Feint (party physical mitigation)")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
    }
}
