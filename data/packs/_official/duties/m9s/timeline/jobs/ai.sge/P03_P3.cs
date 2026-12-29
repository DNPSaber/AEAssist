using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M9S.Sage;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 97091, 117091);

        plan.OnMechanic("p3", "p3_45935_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 致命的闭幕曲 (魔法全屏/致命) · 坚角清汁10%群减与HoT", "[H2] P3 Finale Fatale (Magical Raidwide/Lethal) - Kerachole")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3", "p3_45942_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 共振波 (魔法多段/中伤) · 坚角清汁10%群减与HoT", "[H2] P3 Blast Beat (Magical MultiHit/Med, 8 hits) - Kerachole")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3", "p3_45938_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 贪欲无厌 (魔法全屏/高伤) · 坚角清汁10%群减与HoT", "[H2] P3 Insatiable Thirst (Magical Raidwide/High) - Kerachole")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3", "p3_45970_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 以太流失 (魔法多段/高伤) · 整体论群盾与10%群减", "[H2] P3 Aetherletting (Magical MultiHit/High, 6 hits) - Holos")
            .UseCommand("mit.party.holos")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3", "p3_45933_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 全场杀伤 (魔法全屏/高伤) · 泛海马全团多层盾", "[H2] P3 Crowd Kill (Magical Raidwide/High) - Panhaima")
            .UseCommand("mit.party.panhaima")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3", "p3_45926_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 施虐的尖啸 (魔法全屏/高伤) · 泛海马全团多层盾", "[H2] P3 Sadistic Screech (Magical Raidwide/High) - Panhaima")
            .UseCommand("mit.party.panhaima")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3", "p3_45935_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 致命的闭幕曲 (魔法全屏/致命) · 坚角清汁10%群减与HoT", "[H1] P3 Finale Fatale (Magical Raidwide/Lethal) - Kerachole")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3", "p3_45955_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 粗暴之雨 (魔法多段/中伤) · 坚角清汁10%群减与HoT", "[H1] P3 Brutal Rain (Magical MultiHit/Med, 4 hits) - Kerachole")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3", "p3_45933_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 全场杀伤 (魔法全屏/高伤) · 整体论群盾与10%群减", "[H1] P3 Crowd Kill (Magical Raidwide/High) - Holos")
            .UseCommand("mit.party.holos")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3", "p3_45938_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 贪欲无厌 (魔法全屏/高伤) · 泛海马全团多层盾", "[H1] P3 Insatiable Thirst (Magical Raidwide/High) - Panhaima")
            .UseCommand("mit.party.panhaima")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3", "p3_45951_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 硬核之声 (魔法二连死刑/致命) · 白牛清汁10%单减(MT)", "[H1] P3 Hardcore (Magical TB/Lethal, 2 hits) - Taurochole (MT)")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3", "p3_45970_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 以太流失 (魔法死刑/高伤) · 海马多层单盾(MT)", "[H1] P3 Aetherletting (Magical TB/High, 2 hits) - Haima (MT)")
            .UseCommand("mit.ally.haima", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3", "p3_45951_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 硬核之声 (魔法二连死刑/致命) · 白牛清汁10%单减(ST)", "[H2] P3 Hardcore (Magical TB/Lethal, 2 hits) - Taurochole (ST)")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3", "p3_45970_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 以太流失 (魔法死刑/高伤) · 海马多层单盾(ST)", "[H2] P3 Aetherletting (Magical TB/High, 2 hits) - Haima (ST)")
            .UseCommand("mit.ally.haima", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();
    }
}
