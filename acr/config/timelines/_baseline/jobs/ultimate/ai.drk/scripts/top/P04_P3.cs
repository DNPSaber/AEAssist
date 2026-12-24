using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.DarkKnight;

public sealed class P04_P3Script : ITimelineJobScript
{

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3", "p3-end");

        plan.AllowBurstWindow("p3", 41977, 49977);
        plan.AllowBurstWindow("p3", 104071, 119071);

        plan.OnMechanic("p3_31583_1", TimelineAnchor.Impact, leadMs: 4500, windowMs: 2000)
            .Note("P3 潜在错误：下溢（第1轮HW提前开奉献）", "P3 Cascading Latent Defect (Magical Tankbuster / Low) - Oblation (10% mitigation) [2 hits]")
            .UseCommand("mit.self.oblation")
            .RetryUntilWindowEnd()
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_31584_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .Note("P3 潜在错误：性能（第1轮HW开弃明投暗）", "P3 Latent Performance Defect (Magical Tankbuster / Low) - Dark Mind (personal magic mitigation) [2 hits]")
            .UseCommand("mit.self.dark_mind")
            .RetryUntilWindowEnd()
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_31574_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 严重错误：同步（第1轮HW分摊交雪仇）", "P3 Critical Synchronization Bug (Magical Raidwide / High) - Reprisal (party mitigation) [2 hits]")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_31583_2", TimelineAnchor.Impact, leadMs: 5500, windowMs: 2000)
            .Note("P3 潜在错误：下溢（第2轮HW提前开铁壁）", "P3 Cascading Latent Defect (Magical Tankbuster / Low) - Rampart (20% personal mitigation) [2 hits]")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_31584_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P3 潜在错误：性能（第2轮HW开暗影墙）", "P3 Latent Performance Defect (Magical Tankbuster / Low) - Shadowed Vigil (major personal mitigation) [2 hits]")
            .UseCommand("mit.self.shadow_wall")
            .RetryUntilWindowEnd()
            .Confirm("shadow-wall", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_31574_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 严重错误：同步（第3轮HW分摊交暗黑布道）", "P3 Critical Synchronization Bug (Magical Raidwide / Medium) - Dark Missionary (party magic mitigation) [2 hits]")
            .UseCommand("mit.party.dark_missionary")
            .RetryUntilWindowEnd()
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_31583_4", TimelineAnchor.Impact, leadMs: 4500, windowMs: 2000)
            .Note("P3 潜在错误：下溢（第4轮HW提前开奉献）", "P3 Cascading Latent Defect (Magical Tankbuster / Low) - Oblation (10% mitigation) [2 hits]")
            .UseCommand("mit.self.oblation")
            .RetryUntilWindowEnd()
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_31584_4", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .Note("P3 潜在错误：性能（第4轮HW开弃明投暗）", "P3 Latent Performance Defect (Magical Tankbuster / Low) - Dark Mind (personal magic mitigation) [2 hits]")
            .UseCommand("mit.self.dark_mind")
            .RetryUntilWindowEnd()
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_31588_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 严重错误（HW收尾致命AOE交雪仇）", "P3 Critical Error (Magical Raidwide / Lethal) - Reprisal (party mitigation) [finale]")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
    }
}
