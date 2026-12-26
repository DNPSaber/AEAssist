using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex74.Gunbreaker;

public sealed class P05_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 16718, 31718);
        plan.AllowBurstWindow("p5", 74333, 82333);
        plan.AllowBurstWindow("p5", 136718, 151718);

        plan.OnMechanic("p5", "p5_45706_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5 脱轨捶打 (物理3连死刑/致命) · 伪装物理减伤（可选超火流星逃课）", "[MT] P5 Derailment Siege (Physical TB/Lethal, 3 hits) - Camouflage (Physical, optional Superbolide cheese)")
            .UseCommand("mit.self.camouflage")
            .RetryUntilWindowEnd()
            .Confirm("camouflage", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5", "p5_45706_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5 脱轨捶打 (物理3连死刑/致命) · 伪装物理减伤（可选超火流星逃课）", "[ST] P5 Derailment Siege (Physical TB/Lethal, 3 hits) - Camouflage (Physical, optional Superbolide cheese)")
            .UseCommand("mit.self.camouflage")
            .RetryUntilWindowEnd()
            .Confirm("camouflage", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5", "p5_45707_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5 脱轨捶打 (物理死刑/致命) · 铁壁20%减伤（可选超火流星逃课）", "[MT] P5 Derailment Siege (Physical TB/Lethal) - Rampart (optional Superbolide cheese)")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5", "p5_45707_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5 脱轨捶打 (物理死刑/致命) · 铁壁20%减伤（可选超火流星逃课）", "[ST] P5 Derailment Siege (Physical TB/Lethal) - Rampart (optional Superbolide cheese)")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5", "p5_45669_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5 掉落 (物理2连全屏/高伤) · 雪仇团减", "[MT] P5 Plummet (Physical Raidwide/High, 2 hits) - Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5", "p5_45715_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5 雷电爆发 (魔法2连死刑/致命) · 刚玉之心", "[MT] P5 Lightning Burst (Magical TB/Lethal, 2 hits) - Heart of Corundum")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5", "p5_45715_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5 雷电爆发 (魔法2连死刑/致命) · 大星云大减", "[MT] P5 Lightning Burst (Magical TB/Lethal, 2 hits) - Great Nebula")
            .UseCommand("mit.self.nebula")
            .RetryUntilWindowEnd()
            .Confirm("nebula", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5", "p5_45715_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5 雷电爆发 (魔法2连死刑/致命) · 刚玉之心", "[ST] P5 Lightning Burst (Magical TB/Lethal, 2 hits) - Heart of Corundum")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5", "p5_45715_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5 雷电爆发 (魔法2连死刑/致命) · 大星云大减", "[ST] P5 Lightning Burst (Magical TB/Lethal, 2 hits) - Great Nebula")
            .UseCommand("mit.self.nebula")
            .RetryUntilWindowEnd()
            .Confirm("nebula", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5", "p5_45669_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5 掉落 (物理多段/轻伤) · 雪仇团减", "[ST] P5 Plummet (Physical MultiHit/Low) - Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5", "p5_45706_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5 脱轨捶打 (物理4连死刑/高伤) · 刚玉之心（可选超火流星逃课）", "[MT] P5 Derailment Siege (Physical TB/High, 4 hits) - Heart of Corundum (optional Superbolide cheese)")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5", "p5_45706_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5 脱轨捶打 (物理4连死刑/高伤) · 刚玉之心（可选超火流星逃课）", "[ST] P5 Derailment Siege (Physical TB/High, 4 hits) - Heart of Corundum (optional Superbolide cheese)")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5", "p5_45707_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5 脱轨捶打 (物理死刑/致命) · 极光缓回（可选超火流星逃课）", "[MT] P5 Derailment Siege (Physical TB/Lethal) - Aurora (optional Superbolide cheese)")
            .UseCommand("mit.self.aurora")
            .RetryUntilWindowEnd()
            .Confirm("aurora", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5", "p5_45707_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5 脱轨捶打 (物理死刑/致命) · 极光缓回（可选超火流星逃课）", "[ST] P5 Derailment Siege (Physical TB/Lethal) - Aurora (optional Superbolide cheese)")
            .UseCommand("mit.self.aurora")
            .RetryUntilWindowEnd()
            .Confirm("aurora", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5", "p5_45669_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5 掉落 (物理多段/轻伤) · 雪仇团减", "[MT] P5 Plummet (Physical MultiHit/Low) - Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5", "p5_45681_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5 雷转质射线 (魔法死刑/高伤) · 刚玉之心", "[MT] P5 Electray (Magical TB/High) - Heart of Corundum")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5", "p5_45681_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5 雷转质射线 (魔法死刑/高伤) · 刚玉之心", "[ST] P5 Electray (Magical TB/High) - Heart of Corundum")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5", "p5_45666_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5 雷光一闪 (魔法死刑/高伤) · 铁壁20%减伤", "[MT] P5 Third Rail (Magical TB/High) - Rampart")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5", "p5_45666_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5 雷光一闪 (魔法死刑/高伤) · 铁壁20%减伤", "[ST] P5 Third Rail (Magical TB/High) - Rampart")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
    }
}
