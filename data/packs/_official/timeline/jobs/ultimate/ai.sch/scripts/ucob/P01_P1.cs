using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.Scholar;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.OnPhaseEnter("p1").ApplyMutation("mut.heal.off");

        plan.AllowBurstWindow("p1", 5000, 20000);
        plan.AllowBurstWindow("p1", 125000, 135645);

        plan.OnMechanic("p1", "p1_9900_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P1 火球 · 野战治疗阵10%减伤（Lv50）", "[H1] P1 Fireball - Sacred Soil (Lv50)")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1", "p1_9900_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P1 火球 · 野战治疗阵10%减伤（Lv50）", "[H1] P1 Fireball - Sacred Soil (Lv50)")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1", "p1_9900_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P1 火球 · 野战治疗阵10%减伤（Lv50）", "[H2] P1 Fireball - Sacred Soil (Lv50)")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1", "p1_9900_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P1 火球 · 野战治疗阵10%减伤（Lv50）", "[H2] P1 Fireball - Sacred Soil (Lv50)")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1", "p1_9900_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P1 火球 · 异想的幻光（Lv20）", "[H2] P1 Fireball - Fey Illumination (Lv20)")
            .UseCommand("mit.party.fey_illumination")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1", "p1_9900_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P1 火球 · 召唤炽天（Lv80+，70级同步不可用）", "[H2] P1 Fireball - Summon Seraph (Lv80+)")
            .UseCommand("mit.party.seraph")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1", "p1_9900_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P1 火球 · 异想的幻光（Lv20）", "[H1] P1 Fireball - Fey Illumination (Lv20)")
            .UseCommand("mit.party.fey_illumination")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1", "p1_9900_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P1 火球 · 召唤炽天（Lv80+，70级同步不可用）", "[H1] P1 Fireball - Summon Seraph (Lv80+)")
            .UseCommand("mit.party.seraph")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1", "p1_9900_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P1 火球 · 疾风怒涛之计（Lv90+，70级同步不可用）", "[H2] P1 Fireball - Expedient (Lv90+)")
            .UseCommand("mit.party.expedient")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1", "p1_9897_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P1 死刑 · 深谋远虑之策（Lv62）", "[H1] P1 Death Sentence - Excogitation [target=mt] (Lv62)")
            .UseCommand("mit.ally.excogitation", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1", "p1_9897_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P1 死刑 · 深谋远虑之策（Lv62）", "[H2] P1 Death Sentence - Excogitation [target=st] (Lv62)")
            .UseCommand("mit.ally.excogitation", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1", "p1_9897_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P1 死刑 · 深谋远虑之策（Lv62）", "[H1] P1 Death Sentence - Excogitation [target=mt] (Lv62)")
            .UseCommand("mit.ally.excogitation", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1", "p1_9897_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P1 死刑 · 深谋远虑之策（Lv62）", "[H2] P1 Death Sentence - Excogitation [target=st] (Lv62)")
            .UseCommand("mit.ally.excogitation", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1", "p1_9897_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P1 死刑 · 生命回生法（Lv86+，70级同步不可用）", "[H1] P1 Death Sentence - Protraction [target=mt] (Lv86+)")
            .UseCommand("mit.ally.protraction", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1", "p1_9897_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P1 死刑 · 生命回生法（Lv86+，70级同步不可用）", "[H2] P1 Death Sentence - Protraction [target=st] (Lv86+)")
            .UseCommand("mit.ally.protraction", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1", "p1_9897_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P1 死刑 · 生命回生法（Lv86+，70级同步不可用）", "[H1] P1 Death Sentence - Protraction [target=mt] (Lv86+)")
            .UseCommand("mit.ally.protraction", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1", "p1_9897_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P1 死刑 · 生命回生法（Lv86+，70级同步不可用）", "[H2] P1 Death Sentence - Protraction [target=st] (Lv86+)")
            .UseCommand("mit.ally.protraction", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();
    }
}
