using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Gunbreaker;

public sealed class P07_P6Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p6");

        plan.AllowBurstWindow("p6", 160_381, 175_381);
        plan.HoldBurstWindow("p6", 241_126, 245_884);

        plan.OnMechanic("p6", "p6_32788_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 代码：＊能＊（西格玛）（开场致命AOE交雪仇）", "P6 Run: ****mi* (Sigma Version) (Magical Raidwide / Lethal) - Reprisal (party mitigation) [opener]")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6", "p6_31602_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P6 超能脉冲（西格玛激光死刑交石之心）", "P6 Hyper Pulse (Magical Tankbuster / High) - Heart of Corundum (personal mitigation) [2 hits]")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p6", "p6_31493_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 清除记忆污染S（西格玛期魔法AOE交光之心）", "P6 Storage Violation (Magical Raidwide / Medium) - Heart of Light (party magic mitigation) [2 hits]")
            .UseCommand("mit.party.heart_of_light")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p6", "p6_31625_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P6 你好，近处世界 #1（双T传导交极光）", "P6 Hello, Near World (Magical Tankbuster / High) - Aurora (regen)")
            .UseCommand("mit.self.aurora")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p6", "p6_33197_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P6 太阳射线 #1（西格玛后致命魔法死刑交极光抬血）", "P6 Solar Ray (Magical Tankbuster / Lethal) - Aurora (regen) [tank swap]")
            .UseCommand("mit.self.aurora")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p6", "p6_33197_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P6 太阳射线 #1（西格玛后致命魔法死刑叠石之心）", "P6 Solar Ray (Magical Tankbuster / Lethal) - Heart of Corundum (personal mitigation) [tank swap]")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p6", "p6_31490_1", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .Note("P6 太阳射线 #2（双T死刑第二段交星云）", "P6 Solar Ray (Magical Tankbuster / Lethal) - Great Nebula (major personal mitigation) [tank swap]")
            .UseCommand("mit.self.nebula")
            .RetryUntilWindowEnd()
            .Confirm("nebula", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6", "p6_31490_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P6 太阳射线 #2（双T死刑第二段叠铁壁）", "P6 Solar Ray (Magical Tankbuster / Lethal) - Rampart (20% personal mitigation) [tank swap]")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6", "p6_32789_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 代码：＊能＊（欧米茄）（致命AOE交雪仇）", "P6 Run: ****mi* (Omega Version) (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6", "p6_33040_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P6 你好，远处世界 #2（欧米茄期接毒交石之心）", "P6 Hello, Distant World (Magical Tankbuster / High) - Heart of Corundum (personal mitigation)")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p6", "p6_33197_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P6 太阳射线 #3（欧米茄后致命死刑交极光抬血）", "P6 Solar Ray (Magical Tankbuster / Lethal) - Aurora (regen) [tank swap]")
            .UseCommand("mit.self.aurora")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p6", "p6_33197_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P6 太阳射线 #3（欧米茄后致命死刑叠石之心）", "P6 Solar Ray (Magical Tankbuster / Lethal) - Heart of Corundum (personal mitigation) [tank swap]")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p6", "p6_32626_1", TimelineAnchor.Impact, leadMs: 4500, windowMs: 2000)
            .Note("P6 盲信（转场前上天前先挂雪仇覆盖AOE）", "P6 Blind Faith (Magical Raidwide / High) - Reprisal (party mitigation) [pre-intermission]")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd();
    }
}
