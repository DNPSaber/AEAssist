using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Gunbreaker;

public sealed class P07_P6Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p6");

        plan.AllowBurstWindow("p6", 50_029, 57_928);

        plan.OnMechanic("p6", "p6_11137_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 二运以太炸弹 #1（高伤魔法AOE交光之心）", "P6 Aetheroplasm (Magical Raidwide / High) - Heart of Light (party magic mitigation)")
            .UseCommand("mit.party.heart_of_light")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p6", "p6_11137_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P6 二运以太炸弹 #2（撞球死刑交石之心）", "P6 Aetheroplasm (Magical Tankbuster / High) - Heart of Corundum (personal mitigation)")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6", "p6_11137_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P6 二运以太炸弹 #3（撞球魔法死刑交极光抬血）", "P6 Aetheroplasm (Magical Tankbuster / High) - Aurora (regen) [2 hits]")
            .UseCommand("mit.self.aurora")
            .RetryUntilWindowEnd()
            .Confirm("aurora", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6", "p6_11131_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P6 追踪射线（尾段死刑交石之心）", "P6 Homing Lasers (Magical Tankbuster / Low) - Heart of Corundum (personal mitigation) [finale]")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd();
    }
}
