using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex75.Warrior;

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
            .Note("[MT] 核心熔毁 (魔法8连分摊/高伤) · 摆脱团队护盾(MT错峰)", "[MT] P1 Meltdown (Magical MultiHit/High, 8 hits) - Shake It Off (MT staggered)")
            .UseCommand("mit.party.shake_it_off")
            .RetryUntilWindowEnd()
            .Confirm("shake-it-off", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1", "p1_50049_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 流星雨2 (魔法全屏/致命) · 摆脱团队护盾(MT错峰)", "[MT] P1 Meteorain 2 (Magical Raidwide/Lethal) - Shake It Off (MT staggered)")
            .UseCommand("mit.party.shake_it_off")
            .RetryUntilWindowEnd()
            .Confirm("shake-it-off", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1", "p1_49984_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 回归重波动 (魔法全屏/致命) · 摆脱团队护盾(ST错峰)", "[ST] P1 Great Return to Nothing (Magical Raidwide/Lethal) - Shake It Off (ST staggered)")
            .UseCommand("mit.party.shake_it_off")
            .RetryUntilWindowEnd()
            .Confirm("shake-it-off", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1", "p1_50044_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 深度冻结 (魔法2连全屏/致命) · 摆脱团队护盾(ST错峰)", "[ST] P1 Deep Freeze (Magical Raidwide/Lethal, 2 hits) - Shake It Off (ST staggered)")
            .UseCommand("mit.party.shake_it_off")
            .RetryUntilWindowEnd()
            .Confirm("shake-it-off", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1", "p1_50007_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 强爆炸1 (魔法双T死刑/高伤) · 原初的血气(可选死斗单吃)", "[MT] P1 Violent Burst 1 (Magical TB/High, 2 hits) - Bloodwhetting (optional Holmgang invuln)")
            .UseCommand("mit.self.bloodwhetting")
            .RetryUntilWindowEnd()
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1", "p1_50007_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 强爆炸1 (魔法双T死刑/高伤) · 复仇30%大减", "[MT] P1 Violent Burst 1 (Magical TB/High, 2 hits) - Vengeance (30% mit)")
            .UseCommand("mit.self.vengeance")
            .RetryUntilWindowEnd()
            .Confirm("vengeance", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1", "p1_50007_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 强爆炸2 (魔法双T死刑/高伤) · 铁壁20%减伤", "[MT] P1 Violent Burst 2 (Magical TB/High, 2 hits) - Rampart (20% mit)")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1", "p1_50007_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 强爆炸2 (魔法双T死刑/高伤) · 战栗抬血上限", "[MT] P1 Violent Burst 2 (Magical TB/High, 2 hits) - Thrill of Battle")
            .UseCommand("mit.self.thrill")
            .RetryUntilWindowEnd()
            .Confirm("thrill-of-battle", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1", "p1_50007_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 强爆炸1 (魔法双T死刑/高伤) · 原初的血气(可选死斗单吃)", "[ST] P1 Violent Burst 1 (Magical TB/High, 2 hits) - Bloodwhetting (optional Holmgang invuln)")
            .UseCommand("mit.self.bloodwhetting")
            .RetryUntilWindowEnd()
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1", "p1_50007_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 强爆炸1 (魔法双T死刑/高伤) · 复仇30%大减", "[ST] P1 Violent Burst 1 (Magical TB/High, 2 hits) - Vengeance (30% mit)")
            .UseCommand("mit.self.vengeance")
            .RetryUntilWindowEnd()
            .Confirm("vengeance", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1", "p1_50007_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 强爆炸2 (魔法双T死刑/高伤) · 铁壁20%减伤", "[ST] P1 Violent Burst 2 (Magical TB/High, 2 hits) - Rampart (20% mit)")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1", "p1_50007_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 强爆炸2 (魔法双T死刑/高伤) · 战栗抬血上限", "[ST] P1 Violent Burst 2 (Magical TB/High, 2 hits) - Thrill of Battle")
            .UseCommand("mit.self.thrill")
            .RetryUntilWindowEnd()
            .Confirm("thrill-of-battle", timeoutMs: 4000, phaseBound: true);
    }
}
