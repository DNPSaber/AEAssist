using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dmad.Machinist;

public sealed class P05_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 73_898, 88_898);
        plan.AllowBurstWindow("p4", 193_898, 208_898);

        plan.OnMechanic("p4", "p4_47861_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 致命死刑机制（47861 交武装解除）", "P4 _rsv_47861_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Tankbuster / Lethal) - Dismantle (party mitigation) [2 hits]")
            .UseCommand("mit.party.dismantle")
            .RetryUntilWindowEnd()
            .Confirm("dismantle", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4", "p4_47864_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 致命多段机制 #1（47864 交策动）", "P4 _rsv_47864_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Multi-Hit / Lethal) - Tactician (party mitigation) [8 hits]")
            .UseCommand("mit.party.tactician")
            .RetryUntilWindowEnd()
            .Confirm("tactician", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4", "p4_47868_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 致命多段机制 #2（47868 交策动）", "P4 _rsv_47868_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Multi-Hit / Lethal) - Tactician (party mitigation) [3 hits]")
            .UseCommand("mit.party.tactician")
            .RetryUntilWindowEnd()
            .Confirm("tactician", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4", "p4_47884_9", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 致命死刑机制 #9（47884 交武装解除）", "P4 _rsv_47884_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Tankbuster / Lethal) - Dismantle (party mitigation)")
            .UseCommand("mit.party.dismantle")
            .RetryUntilWindowEnd()
            .Confirm("dismantle", timeoutMs: 4000, phaseBound: true);
    }
}
