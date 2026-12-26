using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M9S.Sage;

public sealed class P04_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 74607, 94607);
        plan.AllowBurstWindow("p4", 194607, 214607);

        plan.OnMechanic("p4", "p4_45956_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 魅亡之音1 (魔法全屏/高伤) · 坚角清汁10%群减与HoT", "[H2] P4 Killer Voice 1 (Magical Raidwide/High) - Kerachole")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4", "p4_45926_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 施虐的尖啸 (魔法全屏/高伤) · 坚角清汁10%群减与HoT", "[H2] P4 Sadistic Screech (Magical Raidwide/High) - Kerachole")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4", "p4_45936_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 致命的闭幕曲 (魔法全屏/致命) · 坚角清汁10%群减与HoT", "[H2] P4 Finale Fatale (Magical Raidwide/Lethal) - Kerachole")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4", "p4_45983_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 音速集聚2 (魔法全屏/高伤) · 坚角清汁10%群减与HoT", "[H2] P4 Ultrasonic Amp 2 (Magical Raidwide/High, 4 hits) - Kerachole")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4", "p4_45955_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 粗暴之雨 (魔法收尾AOE/中伤) · 坚角清汁10%群减与HoT", "[H2] P4 Brutal Rain (Magical Raidwide/Med, finale) - Kerachole")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4", "p4_45956_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 魅亡之音2 (魔法全屏/高伤) · 整体论群盾与10%群减", "[H2] P4 Killer Voice 2 (Magical Raidwide/High) - Holos")
            .UseCommand("mit.party.holos")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4", "p4_45985_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 血锁牢狱 (魔法全屏/高伤) · 整体论群盾与10%群减", "[H2] P4 Bloody Bondage (Magical Raidwide/High, 2 hits) - Holos")
            .UseCommand("mit.party.holos")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4", "p4_45982_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 音速流散 (魔法全屏/高伤) · 泛海马全团多层盾", "[H2] P4 Ultrasonic Spread (Magical Raidwide/High, 2 hits) - Panhaima")
            .UseCommand("mit.party.panhaima")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4", "p4_45933_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 全场杀伤 (魔法全屏/高伤) · 哲学增疗与全团HoT", "[H2] P4 Crowd Kill (Magical Raidwide/High) - Philosophia")
            .UseCommand("mit.party.philosophia")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4", "p4_45956_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 魅亡之音2 (魔法全屏/高伤) · 坚角清汁10%群减与HoT", "[H1] P4 Killer Voice 2 (Magical Raidwide/High) - Kerachole")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4", "p4_45936_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 致命的闭幕曲 (魔法全屏/致命) · 坚角清汁10%群减与HoT", "[H1] P4 Finale Fatale (Magical Raidwide/Lethal) - Kerachole")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4", "p4_45985_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 血锁牢狱 (魔法全屏/高伤) · 坚角清汁10%群减与HoT", "[H1] P4 Bloody Bondage (Magical Raidwide/High, 2 hits) - Kerachole")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4", "p4_45933_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 全场杀伤 (魔法全屏/高伤) · 整体论群盾与10%群减", "[H1] P4 Crowd Kill (Magical Raidwide/High) - Holos")
            .UseCommand("mit.party.holos")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4", "p4_45955_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 粗暴之雨 (魔法收尾AOE/中伤) · 整体论群盾与10%群减", "[H1] P4 Brutal Rain (Magical Raidwide/Med, finale) - Holos")
            .UseCommand("mit.party.holos")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4", "p4_45982_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 音速流散 (魔法全屏/高伤) · 泛海马全团多层盾", "[H1] P4 Ultrasonic Spread (Magical Raidwide/High, 2 hits) - Panhaima")
            .UseCommand("mit.party.panhaima")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4", "p4_45963_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 掉落1 (物理坦克塔死刑/中伤) · 白牛清汁10%单减(MT)", "[H1] P4 Plummet 1 (Physical TB/Med, 2 hits) - Taurochole (MT)")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4", "p4_47235_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 音速流散1 (魔法死刑/致命) · 白牛清汁10%单减(MT)", "[H1] P4 Ultrasonic Spread 1 (Magical TB/Lethal) - Taurochole (MT)")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4", "p4_45987_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 爆炸 (魔法死刑/高伤) · 白牛清汁10%单减(MT)", "[H1] P4 Explosion (Magical TB/High) - Taurochole (MT)")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4", "p4_47235_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 音速流散2 (魔法死刑/致命) · 海马多层单盾(MT)", "[H1] P4 Ultrasonic Spread 2 (Magical TB/Lethal) - Haima (MT)")
            .UseCommand("mit.ally.haima", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4", "p4_45963_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 掉落1 (物理坦克塔死刑/中伤) · 白牛清汁10%单减(ST)", "[H2] P4 Plummet 1 (Physical TB/Med, 2 hits) - Taurochole (ST)")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4", "p4_47235_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 音速流散1 (魔法死刑/致命) · 白牛清汁10%单减(ST)", "[H2] P4 Ultrasonic Spread 1 (Magical TB/Lethal) - Taurochole (ST)")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4", "p4_45987_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 爆炸 (魔法死刑/高伤) · 白牛清汁10%单减(ST)", "[H2] P4 Explosion (Magical TB/High) - Taurochole (ST)")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4", "p4_47235_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 音速流散2 (魔法死刑/致命) · 海马多层单盾(ST)", "[H2] P4 Ultrasonic Spread 2 (Magical TB/Lethal) - Haima (ST)")
            .UseCommand("mit.ally.haima", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();
    }
}
