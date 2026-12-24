using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Samurai;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.HoldBurstWindow("p3", 31_699, 44_024);
        plan.AllowBurstWindow("p3", 44_024, 59_024);
        plan.AllowBurstWindow("p3", 70_830, 78_830);
        plan.AllowBurstWindow("p3", 130_830, 138_492);

        plan.OnMechanic("p3_11152_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .Note("P3 大地之怒（土神入场致命全团AOE交天眼通）", "P3 Earthen Fury (Magical Raidwide / Lethal) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .RetryUntilWindowEnd()
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_11107_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 山崩1（物理死刑交牵制）", "P3 Mountain Buster (Physical Tankbuster / Lethal) - Feint (party physical mitigation)")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_11106_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P3 碎岩2（物理死刑交天眼通）", "P3 Rock Buster (Physical Tankbuster / Medium) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .RetryUntilWindowEnd()
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_11107_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 山崩2（物理死刑交牵制）", "P3 Mountain Buster (Physical Tankbuster / Lethal) - Feint (party physical mitigation)")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3_11106_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P3 碎岩3（高伤物理死刑交天眼通）", "P3 Rock Buster (Physical Tankbuster / High) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .RetryUntilWindowEnd()
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
    }
}
