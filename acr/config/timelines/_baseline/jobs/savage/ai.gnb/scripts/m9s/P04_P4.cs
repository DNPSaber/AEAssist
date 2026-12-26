using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M9S.Gunbreaker;

public sealed class P04_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 14607, 22607);
        plan.AllowBurstWindow("p4", 74607, 89607);
        plan.AllowBurstWindow("p4", 134607, 142607);
        plan.AllowBurstWindow("p4", 194607, 209607);

        plan.OnMechanic("p4", "p4_45926_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 施虐的尖啸 (魔法全屏/高伤) · 雪仇团减", "[MT] P4 Sadistic Screech (Magical Raidwide/High) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4", "p4_45983_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 音速集聚2 (魔法全屏/高伤) · 雪仇团减", "[MT] P4 Ultrasonic Amp 2 (Magical Raidwide/High, 4 hits) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4", "p4_45955_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 粗暴之雨 (魔法收尾AOE/中伤) · 雪仇团减", "[MT] P4 Brutal Rain (Magical Raidwide/Med, finale) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4", "p4_45933_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 全场杀伤 (魔法全屏/高伤) · 雪仇团减", "[ST] P4 Crowd Kill (Magical Raidwide/High) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4", "p4_45985_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 血锁牢狱 (魔法全屏/高伤) · 雪仇团减", "[ST] P4 Bloody Bondage (Magical Raidwide/High, 2 hits) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4", "p4_45936_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 致命的闭幕曲 (魔法全屏/致命) · 光之心魔法团减", "[MT] P4 Finale Fatale (Magical Raidwide/Lethal) - Heart of Light (party magic mitigation)")
            .UseCommand("mit.party.heart_of_light")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-light", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4", "p4_45955_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 粗暴之雨 (魔法收尾AOE/中伤) · 光之心魔法团减", "[MT] P4 Brutal Rain (Magical Raidwide/Med, finale) - Heart of Light (party magic mitigation)")
            .UseCommand("mit.party.heart_of_light")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-light", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4", "p4_45926_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 施虐的尖啸 (魔法全屏/高伤) · 光之心魔法团减", "[ST] P4 Sadistic Screech (Magical Raidwide/High) - Heart of Light (party magic mitigation)")
            .UseCommand("mit.party.heart_of_light")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-light", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4", "p4_45985_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 血锁牢狱 (魔法全屏/高伤) · 光之心魔法团减", "[ST] P4 Bloody Bondage (Magical Raidwide/High, 2 hits) - Heart of Light (party magic mitigation)")
            .UseCommand("mit.party.heart_of_light")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-light", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4", "p4_45963_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 掉落1 (物理坦克塔死刑/中伤) · 伪装（物理塔招架）", "[MT] P4 Plummet 1 (Physical TB/Med, 2 hits) - Camouflage (physical tower parry)")
            .UseCommand("mit.self.camouflage")
            .RetryUntilWindowEnd()
            .Confirm("camouflage", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4", "p4_45963_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 掉落1 (物理坦克塔死刑/中伤) · 刚玉之心（物理塔）", "[MT] P4 Plummet 1 (Physical TB/Med, 2 hits) - Heart of Corundum (physical tower)")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4", "p4_45963_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 掉落2 (物理坦克塔死刑/中伤) · 铁壁（物理塔）", "[MT] P4 Plummet 2 (Physical TB/Med, 2 hits) - Rampart (physical tower)")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4", "p4_45963_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 掉落3 (物理坦克塔死刑/中伤) · 刚玉之心（物理塔）", "[MT] P4 Plummet 3 (Physical TB/Med, 2 hits) - Heart of Corundum (physical tower)")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4", "p4_45963_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 掉落3 (物理坦克塔死刑/中伤) · 极光支援搭档T", "[MT] P4 Plummet 3 (Physical TB/Med, 2 hits) - Aurora (co-tank regen)")
            .UseCommand("mit.ally.aurora", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4", "p4_47235_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 音速流散1 (魔法死刑/致命) · 大星云", "[MT] P4 Ultrasonic Spread 1 (Magical TB/Lethal) - Great Nebula")
            .UseCommand("mit.self.nebula")
            .RetryUntilWindowEnd()
            .Confirm("nebula", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4", "p4_47235_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 音速流散1 (魔法死刑/致命) · 刚玉之心", "[MT] P4 Ultrasonic Spread 1 (Magical TB/Lethal) - Heart of Corundum")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4", "p4_47235_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 音速流散2 (魔法死刑/致命) · 铁壁", "[MT] P4 Ultrasonic Spread 2 (Magical TB/Lethal) - Rampart")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4", "p4_47235_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 音速流散2 (魔法死刑/致命) · 刚玉之心", "[MT] P4 Ultrasonic Spread 2 (Magical TB/Lethal) - Heart of Corundum")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4", "p4_45987_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 爆炸 (魔法死刑/高伤) · 刚玉之心", "[MT] P4 Explosion (Magical TB/High) - Heart of Corundum")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4", "p4_45987_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 爆炸 (魔法死刑/高伤) · 极光支援搭档T", "[MT] P4 Explosion (Magical TB/High) - Aurora (co-tank regen)")
            .UseCommand("mit.ally.aurora", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4", "p4_45963_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 掉落1 (物理坦克塔死刑/中伤) · 伪装（物理塔招架）", "[ST] P4 Plummet 1 (Physical TB/Med, 2 hits) - Camouflage (physical tower parry)")
            .UseCommand("mit.self.camouflage")
            .RetryUntilWindowEnd()
            .Confirm("camouflage", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4", "p4_45963_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 掉落1 (物理坦克塔死刑/中伤) · 刚玉之心（物理塔）", "[ST] P4 Plummet 1 (Physical TB/Med, 2 hits) - Heart of Corundum (physical tower)")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4", "p4_45963_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 掉落2 (物理坦克塔死刑/中伤) · 铁壁（物理塔）", "[ST] P4 Plummet 2 (Physical TB/Med, 2 hits) - Rampart (physical tower)")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4", "p4_45963_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 掉落3 (物理坦克塔死刑/中伤) · 刚玉之心（物理塔）", "[ST] P4 Plummet 3 (Physical TB/Med, 2 hits) - Heart of Corundum (physical tower)")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4", "p4_45963_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 掉落3 (物理坦克塔死刑/中伤) · 极光支援搭档T", "[ST] P4 Plummet 3 (Physical TB/Med, 2 hits) - Aurora (co-tank regen)")
            .UseCommand("mit.ally.aurora", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4", "p4_47235_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 音速流散1 (魔法死刑/致命) · 大星云", "[ST] P4 Ultrasonic Spread 1 (Magical TB/Lethal) - Great Nebula")
            .UseCommand("mit.self.nebula")
            .RetryUntilWindowEnd()
            .Confirm("nebula", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4", "p4_47235_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 音速流散1 (魔法死刑/致命) · 刚玉之心", "[ST] P4 Ultrasonic Spread 1 (Magical TB/Lethal) - Heart of Corundum")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4", "p4_47235_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 音速流散2 (魔法死刑/致命) · 铁壁", "[ST] P4 Ultrasonic Spread 2 (Magical TB/Lethal) - Rampart")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4", "p4_47235_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 音速流散2 (魔法死刑/致命) · 刚玉之心", "[ST] P4 Ultrasonic Spread 2 (Magical TB/Lethal) - Heart of Corundum")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4", "p4_45987_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 爆炸 (魔法死刑/高伤) · 刚玉之心", "[ST] P4 Explosion (Magical TB/High) - Heart of Corundum")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4", "p4_45987_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 爆炸 (魔法死刑/高伤) · 极光支援搭档T", "[ST] P4 Explosion (Magical TB/High) - Aurora (co-tank regen)")
            .UseCommand("mit.ally.aurora", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();
    }
}
