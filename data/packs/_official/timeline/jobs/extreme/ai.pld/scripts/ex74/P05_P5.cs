using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex74.Paladin;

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
            .Note("[MT] P5 脱轨捶打 (物理3连死刑/致命) · 壁垒物理格挡（可选神圣领域逃课）", "[MT] P5 Derailment Siege (Physical TB/Lethal, 3 hits) - Bulwark (Physical, optional Hallowed Ground cheese)")
            .UseCommand("mit.self.bulwark")
            .RetryUntilWindowEnd()
            .Confirm("bulwark", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5", "p5_45706_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5 脱轨捶打 (物理3连死刑/致命) · 壁垒物理格挡（可选神圣领域逃课）", "[ST] P5 Derailment Siege (Physical TB/Lethal, 3 hits) - Bulwark (Physical, optional Hallowed Ground cheese)")
            .UseCommand("mit.self.bulwark")
            .RetryUntilWindowEnd()
            .Confirm("bulwark", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5", "p5_45707_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5 脱轨捶打 (物理死刑/致命) · 铁壁20%减伤（可选神圣领域逃课）", "[MT] P5 Derailment Siege (Physical TB/Lethal) - Rampart (optional Hallowed Ground cheese)")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5", "p5_45707_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5 脱轨捶打 (物理死刑/致命) · 铁壁20%减伤（可选神圣领域逃课）", "[ST] P5 Derailment Siege (Physical TB/Lethal) - Rampart (optional Hallowed Ground cheese)")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5", "p5_45669_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5 掉落 (物理2连全屏/高伤) · 雪仇团减", "[MT] P5 Plummet (Physical Raidwide/High, 2 hits) - Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5", "p5_45669_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5 掉落 (物理2连全屏/高伤) · 神圣幕帘团盾", "[ST] P5 Plummet (Physical Raidwide/High, 2 hits) - Divine Veil")
            .UseCommand("mit.party.divine_veil")
            .RetryUntilWindowEnd()
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5", "p5_45669_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5 掉落 (物理3连多段/高伤) · 武装戍卫团减", "[MT] P5 Plummet (Physical MultiHit/High, 3 hits) - Passage of Arms")
            .UseCommand("mit.party.passage_of_arms")
            .RetryUntilWindowEnd()
            .Confirm("passage-of-arms", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5", "p5_45669_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5 掉落 (物理3连多段/高伤) · 武装戍卫团减", "[ST] P5 Plummet (Physical MultiHit/High, 3 hits) - Passage of Arms")
            .UseCommand("mit.party.passage_of_arms")
            .RetryUntilWindowEnd()
            .Confirm("passage-of-arms", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5", "p5_45715_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5 雷电爆发 (魔法2连死刑/致命) · 极致防御大减", "[MT] P5 Lightning Burst (Magical TB/Lethal, 2 hits) - Guardian")
            .UseCommand("mit.self.sentinel")
            .RetryUntilWindowEnd()
            .Confirm("sentinel", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5", "p5_45715_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5 雷电爆发 (魔法2连死刑/致命) · 圣盾阵叠减", "[MT] P5 Lightning Burst (Magical TB/Lethal, 2 hits) - Holy Sheltron")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5", "p5_45715_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5 雷电爆发 (魔法2连死刑/致命) · 极致防御大减", "[ST] P5 Lightning Burst (Magical TB/Lethal, 2 hits) - Guardian")
            .UseCommand("mit.self.sentinel")
            .RetryUntilWindowEnd()
            .Confirm("sentinel", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5", "p5_45715_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5 雷电爆发 (魔法2连死刑/致命) · 圣盾阵叠减", "[ST] P5 Lightning Burst (Magical TB/Lethal, 2 hits) - Holy Sheltron")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5", "p5_45669_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5 掉落 (物理多段/轻伤) · 神圣幕帘团盾", "[MT] P5 Plummet (Physical MultiHit/Low) - Divine Veil")
            .UseCommand("mit.party.divine_veil")
            .RetryUntilWindowEnd()
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5", "p5_45669_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5 掉落 (物理多段/轻伤) · 雪仇团减", "[ST] P5 Plummet (Physical MultiHit/Low) - Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5", "p5_45706_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5 脱轨捶打 (物理4连死刑/高伤) · 圣盾阵覆盖连续捶打（可选神圣领域逃课）", "[MT] P5 Derailment Siege (Physical TB/High, 4 hits) - Holy Sheltron covers siege hits (optional Hallowed Ground cheese)")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5", "p5_45706_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5 脱轨捶打 (物理4连死刑/高伤) · 圣盾阵覆盖连续捶打（可选神圣领域逃课）", "[ST] P5 Derailment Siege (Physical TB/High, 4 hits) - Holy Sheltron covers siege hits (optional Hallowed Ground cheese)")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5", "p5_45669_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5 掉落 (物理多段/轻伤) · 雪仇团减", "[MT] P5 Plummet (Physical MultiHit/Low) - Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5", "p5_45669_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5 掉落 (物理多段/轻伤) · 神圣幕帘团盾", "[ST] P5 Plummet (Physical MultiHit/Low) - Divine Veil")
            .UseCommand("mit.party.divine_veil")
            .RetryUntilWindowEnd()
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5", "p5_45681_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5 雷转质射线 (魔法死刑/高伤) · 铁壁20%减伤", "[MT] P5 Electray (Magical TB/High) - Rampart")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5", "p5_45681_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5 雷转质射线 (魔法死刑/高伤) · 铁壁20%减伤", "[ST] P5 Electray (Magical TB/High) - Rampart")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5", "p5_45666_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5 雷光一闪 (魔法死刑/高伤) · 圣盾阵", "[MT] P5 Third Rail (Magical TB/High) - Holy Sheltron")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5", "p5_45666_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5 雷光一闪 (魔法死刑/高伤) · 圣盾阵", "[ST] P5 Third Rail (Magical TB/High) - Holy Sheltron")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();
    }
}
