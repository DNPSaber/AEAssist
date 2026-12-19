using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Gunbreaker;

public sealed class P05_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 82_362, 92_170);

        plan.OnMechanic("p5", "p5_25531_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5 攻击 #1（开场平A死刑交石之心）", "P5 attack (Physical Tankbuster / Medium) - Heart of Corundum (personal mitigation) [opener, 2 hits]")
            .UseCommand("mit.self.heart_of_corundum")
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5", "p5_27530_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P5 螺旋枪（风枪期魔法死刑交极光抬血）", "P5 Spiral Pierce (Magical Tankbuster / Lethal) - Aurora (regen) [2 hits]")
            .UseCommand("mit.self.aurora");

        plan.OnMechanic("p5", "p5_27530_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5 螺旋枪（风枪期魔法死刑叠石之心）", "P5 Spiral Pierce (Magical Tankbuster / Lethal) - Heart of Corundum (personal mitigation) [2 hits]")
            .UseCommand("mit.self.heart_of_corundum");

        plan.OnMechanic("p5", "p5_25542_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 古代爆震 #1（风枪落地致命魔法AOE交光之心）", "P5 Ancient Quaga (Magical Raidwide / Lethal) - Heart of Light (party magic mitigation) [post-retarget]")
            .UseCommand("mit.party.heart_of_light");

        plan.OnMechanic("p5", "p5_25543_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 天踵 #1（致命死刑交铁壁）", "P5 Heavenly Heel (Physical Tankbuster / Lethal) - Rampart (20% personal mitigation) [tank swap]")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5", "p5_25543_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5 天踵 #1（致命死刑叠石之心）", "P5 Heavenly Heel (Physical Tankbuster / Lethal) - Heart of Corundum (personal mitigation) [tank swap]")
            .UseCommand("mit.self.heart_of_corundum")
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5", "p5_25541_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 阿斯卡隆之威 #1（致命顺劈交星云）", "P5 Ascalon's Might (Physical Tankbuster / Lethal) - Great Nebula (major personal mitigation) [tank swap, 3 hits]")
            .UseCommand("mit.self.nebula")
            .Confirm("nebula", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5", "p5_25541_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P5 阿斯卡隆之威 #1（致命顺劈叠极光）", "P5 Ascalon's Might (Physical Tankbuster / Lethal) - Aurora (regen) [tank swap, 3 hits]")
            .UseCommand("mit.self.aurora")
            .Confirm("aurora", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5", "p5_25553_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5 龙眼之邪（死刻期间死刑交石之心）", "P5 the Dragon's Gaze (Magical Tankbuster / Low) - Heart of Corundum (personal mitigation)")
            .UseCommand("mit.self.heart_of_corundum");

        plan.OnMechanic("p5", "p5_25542_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 古代爆震 #2（死刻落地致命AOE交雪仇）", "P5 Ancient Quaga (Magical Raidwide / Lethal) - Reprisal (party mitigation) [post-retarget]")
            .UseCommand("mit.party.reprisal");

        plan.OnMechanic("p5", "p5_25531_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5 攻击 #3（尾段平A交石之心）", "P5 attack (Physical Tankbuster / High) - Heart of Corundum (personal mitigation) [finale, tank swap]")
            .UseCommand("mit.self.heart_of_corundum")
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5", "p5_25543_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P5 天踵 #2（尾段死刑交极光抬血）", "P5 Heavenly Heel (Physical Tankbuster / High) - Aurora (regen) [finale, tank swap]")
            .UseCommand("mit.self.aurora")
            .Confirm("aurora", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5", "p5_25541_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5 阿斯卡隆之威 #2（尾段顺劈开超火流星）", "P5 Ascalon's Might (Physical Tankbuster / High) - Superbolide (invuln) [finale, tank swap, 3 hits]")
            .UseCommand("mit.self.superbolide");
    }
}
