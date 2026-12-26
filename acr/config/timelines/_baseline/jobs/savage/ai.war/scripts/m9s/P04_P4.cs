using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M9S.Warrior;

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
            .Note("[MT] 致命的闭幕曲 (魔法全屏/致命) · 摆脱团队护盾", "[MT] P4 Finale Fatale (Magical Raidwide/Lethal) - Shake It Off (party shield)")
            .UseCommand("mit.party.shake_it_off")
            .RetryUntilWindowEnd()
            .Confirm("shake-it-off", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4", "p4_45955_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 粗暴之雨 (魔法收尾AOE/中伤) · 摆脱团队护盾", "[MT] P4 Brutal Rain (Magical Raidwide/Med, finale) - Shake It Off (party shield)")
            .UseCommand("mit.party.shake_it_off")
            .RetryUntilWindowEnd()
            .Confirm("shake-it-off", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4", "p4_45926_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 施虐的尖啸 (魔法全屏/高伤) · 摆脱团队护盾", "[ST] P4 Sadistic Screech (Magical Raidwide/High) - Shake It Off (party shield)")
            .UseCommand("mit.party.shake_it_off")
            .RetryUntilWindowEnd()
            .Confirm("shake-it-off", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4", "p4_45985_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 血锁牢狱 (魔法全屏/高伤) · 摆脱团队护盾", "[ST] P4 Bloody Bondage (Magical Raidwide/High, 2 hits) - Shake It Off (party shield)")
            .UseCommand("mit.party.shake_it_off")
            .RetryUntilWindowEnd()
            .Confirm("shake-it-off", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4", "p4_45963_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 掉落1 (物理坦克塔死刑/中伤) · 铁壁（物理塔）", "[MT] P4 Plummet 1 (Physical TB/Med, 2 hits) - Rampart (physical tower)")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4", "p4_45963_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 掉落1 (物理坦克塔死刑/中伤) · 原初的血气（物理塔）", "[MT] P4 Plummet 1 (Physical TB/Med, 2 hits) - Bloodwhetting (physical tower)")
            .UseCommand("mit.self.bloodwhetting")
            .RetryUntilWindowEnd()
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4", "p4_45963_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 掉落3 (物理坦克塔死刑/中伤) · 原初的勇猛支援搭档T（物理塔）", "[MT] P4 Plummet 3 (Physical TB/Med, 2 hits) - Nascent Flash (co-tank support)")
            .UseCommand("mit.ally.nascent_flash", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4", "p4_47235_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 音速流散1 (魔法死刑/致命) · 铁壁", "[MT] P4 Ultrasonic Spread 1 (Magical TB/Lethal) - Rampart")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4", "p4_47235_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 音速流散1 (魔法死刑/致命) · 戮罪40%大减", "[MT] P4 Ultrasonic Spread 1 (Magical TB/Lethal) - Damnation")
            .UseCommand("mit.self.vengeance")
            .RetryUntilWindowEnd()
            .Confirm("vengeance", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4", "p4_47235_1", TimelineAnchor.Impact, leadMs: 1800, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 音速流散1 (魔法死刑/致命) · 原初的血气", "[MT] P4 Ultrasonic Spread 1 (Magical TB/Lethal) - Bloodwhetting")
            .UseCommand("mit.self.bloodwhetting")
            .RetryUntilWindowEnd()
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4", "p4_47235_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 音速流散2 (魔法死刑/致命) · 战栗抬血", "[MT] P4 Ultrasonic Spread 2 (Magical TB/Lethal) - Thrill of Battle")
            .UseCommand("mit.self.thrill")
            .RetryUntilWindowEnd()
            .Confirm("thrill-of-battle", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4", "p4_47235_2", TimelineAnchor.Impact, leadMs: 1800, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 音速流散2 (魔法死刑/致命) · 原初的血气", "[MT] P4 Ultrasonic Spread 2 (Magical TB/Lethal) - Bloodwhetting")
            .UseCommand("mit.self.bloodwhetting")
            .RetryUntilWindowEnd()
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4", "p4_45987_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 爆炸 (魔法死刑/高伤) · 原初的血气", "[MT] P4 Explosion (Magical TB/High) - Bloodwhetting")
            .UseCommand("mit.self.bloodwhetting")
            .RetryUntilWindowEnd()
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4", "p4_45963_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 掉落1 (物理坦克塔死刑/中伤) · 铁壁（物理塔）", "[ST] P4 Plummet 1 (Physical TB/Med, 2 hits) - Rampart (physical tower)")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4", "p4_45963_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 掉落1 (物理坦克塔死刑/中伤) · 原初的血气（物理塔）", "[ST] P4 Plummet 1 (Physical TB/Med, 2 hits) - Bloodwhetting (physical tower)")
            .UseCommand("mit.self.bloodwhetting")
            .RetryUntilWindowEnd()
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4", "p4_45963_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 掉落3 (物理坦克塔死刑/中伤) · 原初的勇猛支援搭档T（物理塔）", "[ST] P4 Plummet 3 (Physical TB/Med, 2 hits) - Nascent Flash (co-tank support)")
            .UseCommand("mit.ally.nascent_flash", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4", "p4_47235_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 音速流散1 (魔法死刑/致命) · 铁壁", "[ST] P4 Ultrasonic Spread 1 (Magical TB/Lethal) - Rampart")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4", "p4_47235_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 音速流散1 (魔法死刑/致命) · 戮罪40%大减", "[ST] P4 Ultrasonic Spread 1 (Magical TB/Lethal) - Damnation")
            .UseCommand("mit.self.vengeance")
            .RetryUntilWindowEnd()
            .Confirm("vengeance", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4", "p4_47235_1", TimelineAnchor.Impact, leadMs: 1800, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 音速流散1 (魔法死刑/致命) · 原初的血气", "[ST] P4 Ultrasonic Spread 1 (Magical TB/Lethal) - Bloodwhetting")
            .UseCommand("mit.self.bloodwhetting")
            .RetryUntilWindowEnd()
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4", "p4_47235_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 音速流散2 (魔法死刑/致命) · 战栗抬血", "[ST] P4 Ultrasonic Spread 2 (Magical TB/Lethal) - Thrill of Battle")
            .UseCommand("mit.self.thrill")
            .RetryUntilWindowEnd()
            .Confirm("thrill-of-battle", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4", "p4_47235_2", TimelineAnchor.Impact, leadMs: 1800, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 音速流散2 (魔法死刑/致命) · 原初的血气", "[ST] P4 Ultrasonic Spread 2 (Magical TB/Lethal) - Bloodwhetting")
            .UseCommand("mit.self.bloodwhetting")
            .RetryUntilWindowEnd()
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4", "p4_45987_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 爆炸 (魔法死刑/高伤) · 原初的血气", "[ST] P4 Explosion (Magical TB/High) - Bloodwhetting")
            .UseCommand("mit.self.bloodwhetting")
            .RetryUntilWindowEnd()
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
    }
}
