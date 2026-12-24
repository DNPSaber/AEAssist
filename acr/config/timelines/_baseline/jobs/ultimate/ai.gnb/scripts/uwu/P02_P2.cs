using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Gunbreaker;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2", "fire-end");

        plan.HoldBurstWindow("p2", 0, 13_525);
        plan.AllowBurstWindow("p2", 13_525, 28_525);
        plan.AllowBurstWindow("p2", 52_656, 60_656);

        plan.OnMechanic("p2", "p2_11102_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2 地狱之火炎 #1（落地全屏AOE交雪仇）", "P2 Hellfire (Magical Raidwide / High) - Reprisal (party mitigation) [post-retarget]")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2", "p2_11095_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P2 火神爆裂（击退前开亲疏自行）", "P2 Vulcan Burst (Magical Knockback / Medium) - Arm's Length (knockback immunity)")
            .UseCommand("util.anti_kb")
            .Confirm("arms-length", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2", "p2_11094_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2 烈焰焚烧 #1（连续死刑交石之心）", "P2 Incinerate (Magical Tankbuster / High) - Heart of Corundum (personal mitigation) [tank swap]")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2", "p2_11094_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 烈焰焚烧 #2（魔法死刑交星云）", "P2 Incinerate (Magical Tankbuster / High) - Great Nebula (major personal mitigation) [tank swap]")
            .UseCommand("mit.self.nebula")
            .RetryUntilWindowEnd()
            .Confirm("nebula", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2", "p2_11099_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P2 灼热咆哮 #1（炎狱之锁期间补极光抬血）", "P2 Inferno Howl (Magical Tankbuster / Low) - Aurora (regen)")
            .UseCommand("mit.self.aurora")
            .RetryUntilWindowEnd()
            .Confirm("aurora", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2", "p2_11102_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2 地狱之火炎 #2（楔子后致命AOE交雪仇）", "P2 Hellfire (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2", "p2_11099_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2 灼热咆哮 #2（平A衔接交石之心）", "P2 Inferno Howl (Magical Tankbuster / Low) - Heart of Corundum (personal mitigation)")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);
    }
}
