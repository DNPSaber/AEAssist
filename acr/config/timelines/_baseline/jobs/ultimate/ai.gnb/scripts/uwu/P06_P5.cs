using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Gunbreaker;

public sealed class P06_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 82_235, 97_235);

        plan.OnMechanic("p5", "p5_11143_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 魔导核爆（开场全屏AOE交雪仇）", "P5 Tank Purge (Magical Raidwide / High) - Reprisal (party mitigation) [opener]")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5", "p5_11129_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P5 吸附式以太炸弹 #1（死刑前置极光自保）", "P5 Viscous Aetheroplasm (Magical Tankbuster / High) - Aurora (regen) [tank swap]")
            .UseCommand("mit.self.aurora")
            .RetryUntilWindowEnd()
            .Confirm("aurora", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5", "p5_11131_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P5 追踪射线 #1（致命魔法死刑叠极光）", "P5 Homing Lasers (Magical Tankbuster / Lethal) - Aurora (regen)")
            .UseCommand("mit.self.aurora")
            .RetryUntilWindowEnd()
            .Confirm("aurora", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5", "p5_11131_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5 追踪射线 #1（致命魔法死刑交石之心）", "P5 Homing Lasers (Magical Tankbuster / Lethal) - Heart of Corundum (personal mitigation)")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5", "p5_11289_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5 火狱之锁（死刑交石之心）", "P5 Infernal Fetters (Magical Tankbuster / Low) - Heart of Corundum (personal mitigation) [2 hits]")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);


        plan.OnMechanic("p5", "p5_11092_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 寒风之啸（一运尾段致命AOE交雪仇）", "P5 Mistral Shriek (Magical Raidwide / Lethal) - Reprisal (party mitigation) [finale]")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5", "p5_11130_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 引爆吸附式炸弹 #2（致命死刑交星云）", "P5 Viscous Aetheroplasm (Magical Tankbuster / Lethal) - Great Nebula (major personal mitigation) [tank swap]")
            .UseCommand("mit.self.nebula")
            .RetryUntilWindowEnd()
            .Confirm("nebula", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5", "p5_11130_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P5 引爆吸附式炸弹 #2（致命死刑叠极光抬血）", "P5 Viscous Aetheroplasm (Magical Tankbuster / Lethal) - Aurora (regen) [tank swap]")
            .UseCommand("mit.self.aurora")
            .RetryUntilWindowEnd()
            .Confirm("aurora", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5", "p5_11131_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 追踪射线 #2（致命死刑交铁壁）", "P5 Homing Lasers (Magical Tankbuster / Lethal) - Rampart (20% personal mitigation) [tank swap]")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5", "p5_11131_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5 追踪射线 #2（致命死刑叠石之心）", "P5 Homing Lasers (Magical Tankbuster / Lethal) - Heart of Corundum (personal mitigation) [tank swap]")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);
    }
}
