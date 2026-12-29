using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex75.Paladin;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 0, 8125);
        plan.AllowBurstWindow("p3", 53125, 61125);
        plan.AllowBurstWindow("p3", 113125, 128125);
        plan.AllowBurstWindow("p3", 173125, 181125);

        plan.OnMechanic("p3", "p3_50030_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 无光的世界 (魔法8连/中伤) · 雪仇团减(MT错峰)", "[MT] P3 Lightless World (Magical MultiHit/Med, 8 hits) - Reprisal (MT staggered)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_50046_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 暗影神圣 (魔法2连全屏/高伤) · 雪仇团减(MT错峰)", "[MT] P3 Shrouded Holy (Magical Raidwide/High, 2 hits) - Reprisal (MT staggered)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_50006_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 爆炸1 (魔法3连/高伤) · 雪仇团减(MT错峰)", "[MT] P3 Burst 1 (Magical MultiHit/High, 3 hits) - Reprisal (MT staggered)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_49972_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 至高无上1 (魔法全屏/高伤) · 雪仇团减(ST错峰)", "[ST] P3 Almagest 1 (Magical Raidwide/High) - Reprisal (ST staggered)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_49984_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 回归重波动 (魔法全屏/致命) · 雪仇团减(ST错峰)", "[ST] P3 Great Return to Nothing (Magical Raidwide/Lethal) - Reprisal (ST staggered)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_49972_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 至高无上2 (魔法全屏/高伤) · 雪仇团减(ST错峰)", "[ST] P3 Almagest 2 (Magical Raidwide/High) - Reprisal (ST staggered)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_50030_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 无光的世界 (魔法8连/中伤) · 神圣幕帘全队护盾(MT错峰)", "[MT] P3 Lightless World (Magical MultiHit/Med, 8 hits) - Divine Veil (MT staggered)")
            .UseCommand("mit.party.divine_veil")
            .RetryUntilWindowEnd()
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_50042_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 核心熔毁 (魔法8连分摊/高伤) · 神圣幕帘全队护盾(MT错峰)", "[MT] P3 Meltdown (Magical MultiHit/High, 8 hits) - Divine Veil (MT staggered)")
            .UseCommand("mit.party.divine_veil")
            .RetryUntilWindowEnd()
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_49984_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 回归重波动 (魔法全屏/致命) · 神圣幕帘全队护盾(ST错峰)", "[ST] P3 Great Return to Nothing (Magical Raidwide/Lethal) - Divine Veil (ST staggered)")
            .UseCommand("mit.party.divine_veil")
            .RetryUntilWindowEnd()
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_49972_1", TimelineAnchor.Impact, leadMs: 1200, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 至高无上1 (魔法全屏/高伤) · 武装戍卫团减(MT)", "[MT] P3 Almagest 1 (Magical Raidwide/High) - Passage of Arms (MT)")
            .UseCommand("mit.party.passage_of_arms")
            .RetryUntilWindowEnd()
            .Confirm("passage-of-arms", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_49972_2", TimelineAnchor.Impact, leadMs: 1200, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 至高无上2 (魔法全屏/高伤) · 武装戍卫团减(MT)", "[MT] P3 Almagest 2 (Magical Raidwide/High) - Passage of Arms (MT)")
            .UseCommand("mit.party.passage_of_arms")
            .RetryUntilWindowEnd()
            .Confirm("passage-of-arms", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_50048_1", TimelineAnchor.Impact, leadMs: 1200, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 零次元 (魔法3连/高伤) · 武装戍卫团减(ST)", "[ST] P3 Dimension Zero (Magical MultiHit/High, 3 hits) - Passage of Arms (ST)")
            .UseCommand("mit.party.passage_of_arms")
            .RetryUntilWindowEnd()
            .Confirm("passage-of-arms", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_50007_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 强爆炸1 (魔法双T死刑/中伤) · 圣盾阵(可选神圣领域无敌单吃)", "[MT] P3 Violent Burst 1 (Magical TB/Med, 2 hits) - Holy Sheltron (optional Hallowed Ground invuln)")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3", "p3_50007_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 强爆炸1 (魔法双T死刑/中伤) · 极端防御30%大减", "[MT] P3 Violent Burst 1 (Magical TB/Med, 2 hits) - Sentinel/Guardian (30% mit)")
            .UseCommand("mit.self.sentinel")
            .RetryUntilWindowEnd()
            .Confirm("sentinel", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_50007_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 强爆炸2 (魔法双T死刑/中伤) · 圣盾阵", "[MT] P3 Violent Burst 2 (Magical TB/Med, 2 hits) - Holy Sheltron")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3", "p3_50007_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 强爆炸2 (魔法双T死刑/中伤) · 铁壁20%减伤", "[MT] P3 Violent Burst 2 (Magical TB/Med, 2 hits) - Rampart (20% mit)")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_50007_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 强爆炸1 (魔法双T死刑/中伤) · 圣盾阵(可选神圣领域无敌单吃)", "[ST] P3 Violent Burst 1 (Magical TB/Med, 2 hits) - Holy Sheltron (optional Hallowed Ground invuln)")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3", "p3_50007_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 强爆炸1 (魔法双T死刑/中伤) · 极端防御30%大减", "[ST] P3 Violent Burst 1 (Magical TB/Med, 2 hits) - Sentinel/Guardian (30% mit)")
            .UseCommand("mit.self.sentinel")
            .RetryUntilWindowEnd()
            .Confirm("sentinel", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_50007_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 强爆炸2 (魔法双T死刑/中伤) · 圣盾阵", "[ST] P3 Violent Burst 2 (Magical TB/Med, 2 hits) - Holy Sheltron")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3", "p3_50007_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 强爆炸2 (魔法双T死刑/中伤) · 铁壁20%减伤", "[ST] P3 Violent Burst 2 (Magical TB/Med, 2 hits) - Rampart (20% mit)")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
    }
}
