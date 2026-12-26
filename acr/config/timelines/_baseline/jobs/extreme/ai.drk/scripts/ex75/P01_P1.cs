using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex75.DarkKnight;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 20000);
        plan.AllowBurstWindow("p1", 65000, 73000);
        plan.AllowBurstWindow("p1", 125000, 140000);

        plan.OnMechanic("p1", "p1_49984_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 回归重波动 (魔法全屏/致命) · 雪仇团减(MT错峰)", "[MT] P1 Great Return to Nothing (Magical Raidwide/Lethal) - Reprisal (MT staggered)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1", "p1_50044_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 深度冻结 (魔法2连全屏/致命) · 雪仇团减(MT错峰)", "[MT] P1 Deep Freeze (Magical Raidwide/Lethal, 2 hits) - Reprisal (MT staggered)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1", "p1_50042_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 核心熔毁 (魔法8连分摊/高伤) · 雪仇团减(ST错峰)", "[ST] P1 Meltdown (Magical MultiHit/High, 8 hits) - Reprisal (ST staggered)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1", "p1_50035_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 集束波动 (魔法2连全屏/高伤) · 雪仇团减(ST错峰)", "[ST] P1 Dense Emptiness (Magical Raidwide/High, 2 hits) - Reprisal (ST staggered)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1", "p1_50042_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 核心熔毁 (魔法8连分摊/高伤) · 暗黑布道10%魔减(MT错峰)", "[MT] P1 Meltdown (Magical MultiHit/High, 8 hits) - Dark Missionary (10% magic mit) (MT staggered)")
            .UseCommand("mit.party.dark_missionary")
            .RetryUntilWindowEnd()
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1", "p1_50049_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 流星雨2 (魔法全屏/致命) · 暗黑布道10%魔减(MT错峰)", "[MT] P1 Meteorain 2 (Magical Raidwide/Lethal) - Dark Missionary (10% magic mit) (MT staggered)")
            .UseCommand("mit.party.dark_missionary")
            .RetryUntilWindowEnd()
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1", "p1_49984_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 回归重波动 (魔法全屏/致命) · 暗黑布道10%魔减(ST错峰)", "[ST] P1 Great Return to Nothing (Magical Raidwide/Lethal) - Dark Missionary (10% magic mit) (ST staggered)")
            .UseCommand("mit.party.dark_missionary")
            .RetryUntilWindowEnd()
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1", "p1_50044_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 深度冻结 (魔法2连全屏/致命) · 暗黑布道10%魔减(ST错峰)", "[ST] P1 Deep Freeze (Magical Raidwide/Lethal, 2 hits) - Dark Missionary (10% magic mit) (ST staggered)")
            .UseCommand("mit.party.dark_missionary")
            .RetryUntilWindowEnd()
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1", "p1_49984_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 回归重波动 (魔法全屏/致命) · 弃暗投明魔法自减", "[MT] P1 Great Return to Nothing (Magical Raidwide/Lethal) - Dark Mind (magic mit)")
            .UseCommand("mit.self.dark_mind")
            .RetryUntilWindowEnd()
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1", "p1_50007_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 强爆炸1 (魔法双T死刑/高伤) · 至黑之夜(可选行尸走肉无敌单吃)", "[MT] P1 Violent Burst 1 (Magical TB/High, 2 hits) - The Blackest Night (optional Living Dead invuln)")
            .UseCommand("mit.self.blackest_night")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1", "p1_50007_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 强爆炸1 (魔法双T死刑/高伤) · 暗影墙/暗影卫30%大减", "[MT] P1 Violent Burst 1 (Magical TB/High, 2 hits) - Shadow Wall/Vigil (30% mit)")
            .UseCommand("mit.self.shadow_wall")
            .RetryUntilWindowEnd()
            .Confirm("shadow-wall", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1", "p1_50007_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 强爆炸2 (魔法双T死刑/高伤) · 奉献10%减伤", "[MT] P1 Violent Burst 2 (Magical TB/High, 2 hits) - Oblation (10% mit)")
            .UseCommand("mit.self.oblation")
            .RetryUntilWindowEnd()
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1", "p1_50007_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 强爆炸2 (魔法双T死刑/高伤) · 铁壁20%减伤", "[MT] P1 Violent Burst 2 (Magical TB/High, 2 hits) - Rampart (20% mit)")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1", "p1_50035_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 集束波动 (魔法2连全屏/高伤) · 弃暗投明魔法自减", "[MT] P1 Dense Emptiness (Magical Raidwide/High, 2 hits) - Dark Mind (magic mit)")
            .UseCommand("mit.self.dark_mind")
            .RetryUntilWindowEnd()
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1", "p1_49984_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 回归重波动 (魔法全屏/致命) · 弃暗投明魔法自减", "[ST] P1 Great Return to Nothing (Magical Raidwide/Lethal) - Dark Mind (magic mit)")
            .UseCommand("mit.self.dark_mind")
            .RetryUntilWindowEnd()
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1", "p1_50007_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 强爆炸1 (魔法双T死刑/高伤) · 至黑之夜(可选行尸走肉无敌单吃)", "[ST] P1 Violent Burst 1 (Magical TB/High, 2 hits) - The Blackest Night (optional Living Dead invuln)")
            .UseCommand("mit.self.blackest_night")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1", "p1_50007_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 强爆炸1 (魔法双T死刑/高伤) · 暗影墙/暗影卫30%大减", "[ST] P1 Violent Burst 1 (Magical TB/High, 2 hits) - Shadow Wall/Vigil (30% mit)")
            .UseCommand("mit.self.shadow_wall")
            .RetryUntilWindowEnd()
            .Confirm("shadow-wall", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1", "p1_50007_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 强爆炸2 (魔法双T死刑/高伤) · 奉献10%减伤", "[ST] P1 Violent Burst 2 (Magical TB/High, 2 hits) - Oblation (10% mit)")
            .UseCommand("mit.self.oblation")
            .RetryUntilWindowEnd()
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1", "p1_50007_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 强爆炸2 (魔法双T死刑/高伤) · 铁壁20%减伤", "[ST] P1 Violent Burst 2 (Magical TB/High, 2 hits) - Rampart (20% mit)")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1", "p1_50035_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 集束波动 (魔法2连全屏/高伤) · 弃暗投明魔法自减", "[ST] P1 Dense Emptiness (Magical Raidwide/High, 2 hits) - Dark Mind (magic mit)")
            .UseCommand("mit.self.dark_mind")
            .RetryUntilWindowEnd()
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);
    }
}
