using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.Viper;

public sealed class P05_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 32_347, 40_347);
        plan.HoldBurstWindow("p3", 92_347, 112_517);
        plan.AllowBurstWindow("p3", 112_517, 132_517);
        plan.AllowBurstWindow("p3", 212_347, 220_347);
        plan.AllowBurstWindow("p3", 232_517, 245_585);

        plan.OnMechanic("p3_9941_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 巴哈姆特·夷为平地（致命物理死刑交牵制）", "P3 Flatten (Physical Tankbuster / Lethal) - Feint (party physical mitigation) [tank swap]")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_9941_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 巴哈姆特·夷为平地（连击前物理死刑交牵制）", "P3 Flatten (Physical Tankbuster / Lethal) - Feint (party physical mitigation)")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
    }
}
