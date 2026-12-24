using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.Scholar;

public sealed class P07_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 70606, 85606);
        plan.AllowBurstWindow("p5", 190606, 205606);

        plan.OnMechanic("p5", "p5_9964_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 无尽顿悟 #1（黄金巴哈致命AOE交野战治疗阵）", "P5 Morn Afah (Magical Raidwide / Lethal) - Sacred Soil (party 10% mitigation & regen)")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5", "p5_9964_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5 无尽顿悟 #1（叠加异想的幻光增疗减魔伤）", "P5 Morn Afah (Magical Raidwide / Lethal) - Fey Illumination (party magic mitigation & heal boost)")
            .UseCommand("mit.party.fey_illumination")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5", "p5_9962_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 死亡轮回 #1（致命死刑交深谋远虑之策）", "P5 Akh Morn (Magical Tankbuster / Lethal) - Excogitation (single-target heal)")
            .UseCommand("mit.ally.excogitation")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5", "p5_9962_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 死亡轮回 #2（致命死刑交生命回生法）", "P5 Akh Morn (Magical Tankbuster / Lethal) - Protraction (max HP & healing boost) [tank swap]")
            .UseCommand("mit.ally.protraction")
            .RetryUntilWindowEnd()
            .Confirm("protraction", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5", "p5_9964_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 无尽顿悟 #2（致命AOE交野战治疗阵）", "P5 Morn Afah (Magical Raidwide / Lethal) - Sacred Soil (party 10% mitigation & regen)")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5", "p5_9964_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5 无尽顿悟 #2（召唤炽天铺慰藉盾）", "P5 Morn Afah (Magical Raidwide / Lethal) - Summon Seraph (party Consolation shields)")
            .UseCommand("mit.party.seraph")
            .RetryUntilWindowEnd()
            .Confirm("summon-seraph", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5", "p5_9962_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 死亡轮回 #3（高伤死刑交深谋远虑之策）", "P5 Akh Morn (Magical Tankbuster / High) - Excogitation (single-target heal) [tank swap]")
            .UseCommand("mit.ally.excogitation")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5", "p5_9963_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 死亡轮回 #3后段（高伤死刑交生命回生法）", "P5 Akh Morn (Magical Tankbuster / High) - Protraction (max HP & healing boost) [tank swap, 4 hits]")
            .UseCommand("mit.ally.protraction")
            .RetryUntilWindowEnd()
            .Confirm("protraction", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5", "p5_9964_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 无尽顿悟 #4（致命AOE交野战治疗阵）", "P5 Morn Afah (Magical Raidwide / Lethal) - Sacred Soil (party 10% mitigation & regen)")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5", "p5_9964_4", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5 无尽顿悟 #4（末段大AOE开疾风怒涛之计）", "P5 Morn Afah (Magical Raidwide / Lethal) - Expedient (party mitigation & sprint)")
            .UseCommand("mit.party.expedient")
            .RetryUntilWindowEnd()
            .Confirm("expedient", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5", "p5_9964_4", TimelineAnchor.Impact, leadMs: 1000, windowMs: 2000)
            .Note("P5 无尽顿悟 #4（开炽天附体全队HoT抬血）", "P5 Morn Afah (Magical Raidwide / Lethal) - Seraphism (party instant shields & HoT)")
            .UseCommand("mit.party.seraphism")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5", "p5_9963_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 死亡轮回 #4后段（死刑兜底交深谋远虑之策）", "P5 Akh Morn (Magical Tankbuster / Medium) - Excogitation (single-target heal) [3 hits]")
            .UseCommand("mit.ally.excogitation")
            .RetryUntilWindowEnd();
    }
}
