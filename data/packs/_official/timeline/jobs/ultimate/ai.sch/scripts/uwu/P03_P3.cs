using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Scholar;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.HoldBurstWindow("p3", 31699, 44024);
        plan.AllowBurstWindow("p3", 44024, 59024);

        plan.OnMechanic("p3", "p3_11111_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 大怒震 · 野战治疗阵", "[H2] Upheaval - Sacred Soil")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3", "p3_11288_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 怒震 · 野战治疗阵", "[H2] Tumult - Sacred Soil")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3", "p3_11152_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 大地之怒 · 炽天 (Lv80+)", "[H2] Earthen Fury - Summon Seraph (Lv80+)")
            .UseCommand("mit.party.seraph")
            .RetryUntilWindowEnd()
            .Confirm("summon-seraph", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_11288_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 怒震 · 疾风怒涛之计 (Lv90+)", "[H2] Tumult - Expedient (Lv90+)")
            .UseCommand("mit.party.expedient")
            .RetryUntilWindowEnd()
            .Confirm("expedient", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_11288_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 怒震 · 异想的幻光（魔法）", "[H2] Tumult - Fey Illumination (Magical)")
            .UseCommand("mit.party.fey_illumination")
            .RetryUntilWindowEnd()
            .Confirm("fey-illumination", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_11107_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 山崩 · 深谋远虑之策 (MT)", "[H2] Mountain Buster - Excogitation (mt)")
            .UseCommand("mit.ally.excogitation", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3", "p3_11107_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 山崩 · 深谋远虑之策 (MT)", "[H2] Mountain Buster - Excogitation (mt)")
            .UseCommand("mit.ally.excogitation", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3", "p3_11107_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 山崩 · 生命回生法 (MT) (Lv86+)", "[H2] Mountain Buster - Protraction (mt) (Lv86+)")
            .UseCommand("mit.ally.protraction", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3", "p3_11107_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 山崩 · 生命回生法 (MT) (Lv86+)", "[H2] Mountain Buster - Protraction (mt) (Lv86+)")
            .UseCommand("mit.ally.protraction", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3", "p3_11152_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 大地之怒 · 野战治疗阵", "[H1] Earthen Fury - Sacred Soil")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3", "p3_11152_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 大地之怒 · 炽天 (Lv80+)", "[H1] Earthen Fury - Summon Seraph (Lv80+)")
            .UseCommand("mit.party.seraph")
            .RetryUntilWindowEnd()
            .Confirm("summon-seraph", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_11288_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 怒震 · 疾风怒涛之计 (Lv90+)", "[H1] Tumult - Expedient (Lv90+)")
            .UseCommand("mit.party.expedient")
            .RetryUntilWindowEnd()
            .Confirm("expedient", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_11288_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 怒震 · 异想的幻光（魔法）", "[H1] Tumult - Fey Illumination (Magical)")
            .UseCommand("mit.party.fey_illumination")
            .RetryUntilWindowEnd()
            .Confirm("fey-illumination", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_11107_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 山崩 · 深谋远虑之策 (MT)", "[H1] Mountain Buster - Excogitation (mt)")
            .UseCommand("mit.ally.excogitation", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3", "p3_11107_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 山崩 · 深谋远虑之策 (MT)", "[H1] Mountain Buster - Excogitation (mt)")
            .UseCommand("mit.ally.excogitation", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3", "p3_11107_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 山崩 · 生命回生法 (MT) (Lv86+)", "[H1] Mountain Buster - Protraction (mt) (Lv86+)")
            .UseCommand("mit.ally.protraction", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3", "p3_11107_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 山崩 · 生命回生法 (MT) (Lv86+)", "[H1] Mountain Buster - Protraction (mt) (Lv86+)")
            .UseCommand("mit.ally.protraction", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();
    }
}
