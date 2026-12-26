using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex75.DarkKnight;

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
            .Note("[MT] 无光的世界 (魔法8连/中伤) · 暗黑布道10%魔减(MT错峰)", "[MT] P3 Lightless World (Magical MultiHit/Med, 8 hits) - Dark Missionary (10% magic mit) (MT staggered)")
            .UseCommand("mit.party.dark_missionary")
            .RetryUntilWindowEnd()
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_50042_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 核心熔毁 (魔法8连分摊/高伤) · 暗黑布道10%魔减(MT错峰)", "[MT] P3 Meltdown (Magical MultiHit/High, 8 hits) - Dark Missionary (10% magic mit) (MT staggered)")
            .UseCommand("mit.party.dark_missionary")
            .RetryUntilWindowEnd()
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_49984_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 回归重波动 (魔法全屏/致命) · 暗黑布道10%魔减(ST错峰)", "[ST] P3 Great Return to Nothing (Magical Raidwide/Lethal) - Dark Missionary (10% magic mit) (ST staggered)")
            .UseCommand("mit.party.dark_missionary")
            .RetryUntilWindowEnd()
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_49972_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 至高无上1 (魔法全屏/高伤) · 弃暗投明魔法自减", "[MT] P3 Almagest 1 (Magical Raidwide/High) - Dark Mind (magic mit)")
            .UseCommand("mit.self.dark_mind")
            .RetryUntilWindowEnd()
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_49984_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 回归重波动 (魔法全屏/致命) · 弃暗投明魔法自减", "[MT] P3 Great Return to Nothing (Magical Raidwide/Lethal) - Dark Mind (magic mit)")
            .UseCommand("mit.self.dark_mind")
            .RetryUntilWindowEnd()
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_50007_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 强爆炸1 (魔法双T死刑/中伤) · 至黑之夜(可选行尸走肉无敌单吃)", "[MT] P3 Violent Burst 1 (Magical TB/Med, 2 hits) - The Blackest Night (optional Living Dead invuln)")
            .UseCommand("mit.self.blackest_night")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3", "p3_50007_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 强爆炸1 (魔法双T死刑/中伤) · 暗影墙/暗影卫30%大减", "[MT] P3 Violent Burst 1 (Magical TB/Med, 2 hits) - Shadow Wall/Vigil (30% mit)")
            .UseCommand("mit.self.shadow_wall")
            .RetryUntilWindowEnd()
            .Confirm("shadow-wall", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_50007_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 强爆炸2 (魔法双T死刑/中伤) · 奉献10%减伤", "[MT] P3 Violent Burst 2 (Magical TB/Med, 2 hits) - Oblation (10% mit)")
            .UseCommand("mit.self.oblation")
            .RetryUntilWindowEnd()
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_50007_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 强爆炸2 (魔法双T死刑/中伤) · 铁壁20%减伤", "[MT] P3 Violent Burst 2 (Magical TB/Med, 2 hits) - Rampart (20% mit)")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_49972_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 至高无上1 (魔法全屏/高伤) · 弃暗投明魔法自减", "[ST] P3 Almagest 1 (Magical Raidwide/High) - Dark Mind (magic mit)")
            .UseCommand("mit.self.dark_mind")
            .RetryUntilWindowEnd()
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_49984_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 回归重波动 (魔法全屏/致命) · 弃暗投明魔法自减", "[ST] P3 Great Return to Nothing (Magical Raidwide/Lethal) - Dark Mind (magic mit)")
            .UseCommand("mit.self.dark_mind")
            .RetryUntilWindowEnd()
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_50007_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 强爆炸1 (魔法双T死刑/中伤) · 至黑之夜(可选行尸走肉无敌单吃)", "[ST] P3 Violent Burst 1 (Magical TB/Med, 2 hits) - The Blackest Night (optional Living Dead invuln)")
            .UseCommand("mit.self.blackest_night")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3", "p3_50007_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 强爆炸1 (魔法双T死刑/中伤) · 暗影墙/暗影卫30%大减", "[ST] P3 Violent Burst 1 (Magical TB/Med, 2 hits) - Shadow Wall/Vigil (30% mit)")
            .UseCommand("mit.self.shadow_wall")
            .RetryUntilWindowEnd()
            .Confirm("shadow-wall", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_50007_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 强爆炸2 (魔法双T死刑/中伤) · 奉献10%减伤", "[ST] P3 Violent Burst 2 (Magical TB/Med, 2 hits) - Oblation (10% mit)")
            .UseCommand("mit.self.oblation")
            .RetryUntilWindowEnd()
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_50007_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 强爆炸2 (魔法双T死刑/中伤) · 铁壁20%减伤", "[ST] P3 Violent Burst 2 (Magical TB/Med, 2 hits) - Rampart (20% mit)")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
    }
}
