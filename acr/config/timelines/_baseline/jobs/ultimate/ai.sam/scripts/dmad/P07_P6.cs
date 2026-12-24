using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dmad.Samurai;

public sealed class P07_P6Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p6");

        plan.AllowBurstWindow("p6", 10_607, 17_636);
        plan.AllowBurstWindow("p6", 65_472, 73_472);
        plan.AllowBurstWindow("p6", 130_607, 145_607);
        plan.AllowBurstWindow("p6", 185_472, 193_472);
        plan.AllowBurstWindow("p6", 250_607, 265_607);

        plan.OnMechanic("p6_47954_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P6 魔法致命死刑1（交天眼通）", "P6 _rsv_47954_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Tankbuster / Lethal) - Tengentsu (personal mitigation) [tank swap, 2 hits]")
            .UseCommand("mit.self.tengentsu")
            .RetryUntilWindowEnd()
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_47939_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P6 高伤死刑1（交天眼通）", "P6 _rsv_47939_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Tankbuster / High) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .RetryUntilWindowEnd()
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_47937_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P6 高伤多段分摊2（交天眼通）", "P6 _rsv_47937_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Multi-Hit / High) - Tengentsu (personal mitigation) [4 hits]")
            .UseCommand("mit.self.tengentsu")
            .RetryUntilWindowEnd()
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_47955_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P6 魔法致命死刑2（交天眼通）", "P6 _rsv_47955_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Tankbuster / Lethal) - Tengentsu (personal mitigation) [tank swap]")
            .UseCommand("mit.self.tengentsu")
            .RetryUntilWindowEnd()
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_47925_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P6 究极连发前置致命AOE（交天眼通）", "P6 _rsv_47925_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Raidwide / Lethal) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .RetryUntilWindowEnd()
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_47926_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P6 究极连发3（致命全团AOE交天眼通）", "P6 _rsv_47926_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Raidwide / Lethal) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .RetryUntilWindowEnd()
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
    }
}
