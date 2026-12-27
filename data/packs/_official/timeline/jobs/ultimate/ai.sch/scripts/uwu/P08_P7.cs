using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Scholar;

public sealed class P08_P7Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p7");

        plan.HoldBurstWindow("p7", 32840, 73112);
        plan.AllowBurstWindow("p7", 73112, 86330);

        plan.OnMechanic("p7", "p7_11147_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 究极 · 野战治疗阵", "[H2] Ultima - Sacred Soil")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7", "p7_11145_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 以太炸弹 · 炽天 (Lv80+)", "[H2] Aetheroplasm - Summon Seraph (Lv80+)")
            .UseCommand("mit.party.seraph")
            .RetryUntilWindowEnd()
            .Confirm("summon-seraph", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p7", "p7_11147_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 究极 · 疾风怒涛之计 (Lv90+)", "[H2] Ultima - Expedient (Lv90+)")
            .UseCommand("mit.party.expedient")
            .RetryUntilWindowEnd()
            .Confirm("expedient", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p7", "p7_11075_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 羽枪 · 深谋远虑之策 (ST)", "[H2] Featherlance - Excogitation (st)")
            .UseCommand("mit.ally.excogitation", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7", "p7_11075_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 羽枪 · 生命回生法 (ST) (Lv86+)", "[H2] Featherlance - Protraction (st) (Lv86+)")
            .UseCommand("mit.ally.protraction", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7", "p7_11147_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 究极 · 野战治疗阵", "[H1] Ultima - Sacred Soil")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7", "p7_11145_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 以太炸弹 · 炽天 (Lv80+)", "[H1] Aetheroplasm - Summon Seraph (Lv80+)")
            .UseCommand("mit.party.seraph")
            .RetryUntilWindowEnd()
            .Confirm("summon-seraph", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p7", "p7_11147_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 究极 · 疾风怒涛之计 (Lv90+)", "[H1] Ultima - Expedient (Lv90+)")
            .UseCommand("mit.party.expedient")
            .RetryUntilWindowEnd()
            .Confirm("expedient", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p7", "p7_11075_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 羽枪 · 深谋远虑之策 (ST)", "[H1] Featherlance - Excogitation (st)")
            .UseCommand("mit.ally.excogitation", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7", "p7_11075_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 羽枪 · 生命回生法 (ST) (Lv86+)", "[H1] Featherlance - Protraction (st) (Lv86+)")
            .UseCommand("mit.ally.protraction", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7", "p7_11144_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 以太波动 · 沉稳咏唱防击退", "[H1] Aetheric Boom - Surecast (anti-KB)")
            .UseCommand("util.anti_kb");
        plan.OnMechanic("p7", "p7_11144_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 以太波动 · 沉稳咏唱防击退", "[H2] Aetheric Boom - Surecast (anti-KB)")
            .UseCommand("util.anti_kb");
    }
}
