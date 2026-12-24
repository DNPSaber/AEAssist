using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Scholar;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.HoldBurstWindow("p3", 31699, 44024);
        plan.AllowBurstWindow("p3", 44024, 59024);

        plan.OnMechanic("p3", "p3_11517_1", TimelineAnchor.Impact, leadMs: 2994, windowMs: 2000)
            .Note("P3 大地粉碎（开场落地AOE交异想的幻光）", "P3 Geocrush (Magical Raidwide / Medium) - Fey Illumination (party magic mitigation & heal boost) [opener, 2 hits]")
            .UseCommand("mit.party.fey_illumination")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3", "p3_11152_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 大地之怒（致命全屏AOE交野战治疗阵）", "P3 Earthen Fury (Magical Raidwide / Lethal) - Sacred Soil (party 10% mitigation & regen)")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3", "p3_11106_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 碎岩 #1（死刑交生命回生法）", "P3 Rock Buster (Physical Tankbuster / Medium) - Protraction (max HP & healing boost)")
            .UseCommand("mit.ally.protraction")
            .RetryUntilWindowEnd()
            .Confirm("protraction", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_11107_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 山崩 #1（致命死刑交深谋远虑之策）", "P3 Mountain Buster (Physical Tankbuster / Lethal) - Excogitation (single-target heal)")
            .UseCommand("mit.ally.excogitation")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3", "p3_11111_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 大怒震（石牢后全屏AOE交野战治疗阵）", "P3 Upheaval (Magical Raidwide / Medium) - Sacred Soil (party 10% mitigation & regen)")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3", "p3_11288_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 怒震连击（跑位+连续AOE开疾风怒涛之计）", "P3 Tumult (Magical Multi-Hit / Medium) - Expedient (party mitigation & sprint) [15 hits]")
            .UseCommand("mit.party.expedient")
            .RetryUntilWindowEnd()
            .Confirm("expedient", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_11110_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 大地粉碎 #2（落点AOE交野战治疗阵）", "P3 Geocrush (Magical Raidwide / Medium) - Sacred Soil (party 10% mitigation & regen)")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3", "p3_11107_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 山崩 #2（致命死刑交深谋远虑之策）", "P3 Mountain Buster (Physical Tankbuster / Lethal) - Excogitation (single-target heal)")
            .UseCommand("mit.ally.excogitation")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3", "p3_11106_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 碎岩 #3（高伤死刑交生命回生法）", "P3 Rock Buster (Physical Tankbuster / High) - Protraction (max HP & healing boost)")
            .UseCommand("mit.ally.protraction")
            .RetryUntilWindowEnd()
            .Confirm("protraction", timeoutMs: 4000, phaseBound: true);
    }
}
