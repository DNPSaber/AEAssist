using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Gunbreaker;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.HoldBurstWindow("p3", 31_699, 44_024);
        plan.AllowBurstWindow("p3", 44_024, 59_024);
        plan.AllowBurstWindow("p3", 70_830, 78_830);
        plan.AllowBurstWindow("p3", 130_830, 138_492);

        plan.OnMechanic("p3", "p3_11152_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 大地之怒（开场致命魔法AOE交光之心）", "P3 Earthen Fury (Magical Raidwide / Lethal) - Heart of Light (party magic mitigation) [opener]")
            .UseCommand("mit.party.heart_of_light")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3", "p3_11106_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 碎岩 #1（三连顺劈死刑起手交铁壁）", "P3 Rock Buster (Physical Tankbuster / Medium) - Rampart (20% personal mitigation) [opener]")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_11107_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 山崩 #1（致命物理死刑交伪装）", "P3 Mountain Buster (Physical Tankbuster / Lethal) - Camouflage (personal mitigation & parry)")
            .UseCommand("mit.self.camouflage")
            .RetryUntilWindowEnd()
            .Confirm("camouflage", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_11107_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P3 山崩 #1（致命物理死刑叠石之心）", "P3 Mountain Buster (Physical Tankbuster / Lethal) - Heart of Corundum (personal mitigation)")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_11111_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 大怒震（石牢后全屏AOE交雪仇）", "P3 Upheaval (Magical Raidwide / Medium) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3", "p3_11106_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 碎岩 #2（连续死刑交星云）", "P3 Rock Buster (Physical Tankbuster / Medium) - Great Nebula (major personal mitigation)")
            .UseCommand("mit.self.nebula")
            .RetryUntilWindowEnd()
            .Confirm("nebula", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_11107_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 山崩 #2（致命物理死刑交伪装）", "P3 Mountain Buster (Physical Tankbuster / Lethal) - Camouflage (personal mitigation & parry)")
            .UseCommand("mit.self.camouflage")
            .RetryUntilWindowEnd()
            .Confirm("camouflage", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_11107_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P3 山崩 #2（致命物理死刑叠石之心）", "P3 Mountain Buster (Physical Tankbuster / Lethal) - Heart of Corundum (personal mitigation)")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_11106_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 碎岩 #3（尾段顺劈死刑交铁壁）", "P3 Rock Buster (Physical Tankbuster / High) - Rampart (20% personal mitigation) [finale]")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
    }
}
