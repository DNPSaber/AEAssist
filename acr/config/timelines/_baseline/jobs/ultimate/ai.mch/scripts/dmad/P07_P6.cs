using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dmad.Machinist;

public sealed class P07_P6Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p6");

        plan.AllowBurstWindow("p6", 10_607, 17_636);
        plan.AllowBurstWindow("p6", 130_607, 145_607);
        plan.AllowBurstWindow("p6", 250_607, 265_607);

        plan.OnMechanic("p6", "p6_50771_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 魔击 #1（最终阶段开场死刑交武装解除）", "P6 Fell Forces (Magical Tankbuster / Lethal) - Dismantle (party mitigation) [opener]")
            .UseCommand("mit.party.dismantle")
            .RetryUntilWindowEnd()
            .Confirm("dismantle", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6", "p6_47955_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 致命死刑机制 #2（47955 交武装解除）", "P6 _rsv_47955_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Tankbuster / Lethal) - Dismantle (party mitigation) [tank swap]")
            .UseCommand("mit.party.dismantle")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p6", "p6_47925_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 致命全屏AOE（47925 交策动覆盖末段究极连发）", "P6 _rsv_47925_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Raidwide / Lethal) - Tactician (party mitigation)")
            .UseCommand("mit.party.tactician")
            .RetryUntilWindowEnd()
            .Confirm("tactician", timeoutMs: 4000, phaseBound: true);
    }
}
