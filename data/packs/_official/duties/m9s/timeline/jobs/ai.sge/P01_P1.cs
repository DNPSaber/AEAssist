using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M9S.Sage;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 25000);

        plan.OnMechanic("p1", "p1_45956_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 魅亡之音 (魔法全屏/高伤) · 坚角清汁10%群减与HoT", "[H2] P1 Killer Voice (Magical Raidwide/High) - Kerachole")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1", "p1_45926_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 施虐的尖啸 (魔法全屏/高伤) · 坚角清汁10%群减与HoT", "[H2] P1 Sadistic Screech (Magical Raidwide/High) - Kerachole")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1", "p1_45942_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 共振波 (魔法多段/中伤) · 整体论群盾与10%群减", "[H2] P1 Blast Beat (Magical MultiHit/Med, 12 hits) - Holos")
            .UseCommand("mit.party.holos")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1", "p1_45955_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 粗暴之雨 (魔法多段/中伤) · 坚角清汁10%群减与HoT", "[H1] P1 Brutal Rain (Magical MultiHit/Med, 3 hits) - Kerachole")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1", "p1_45956_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 魅亡之音 (魔法全屏/高伤) · 整体论群盾与10%群减", "[H1] P1 Killer Voice (Magical Raidwide/High) - Holos")
            .UseCommand("mit.party.holos")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1", "p1_45926_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 施虐的尖啸 (魔法全屏/高伤) · 泛海马全团多层盾", "[H1] P1 Sadistic Screech (Magical Raidwide/High) - Panhaima")
            .UseCommand("mit.party.panhaima")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1", "p1_45951_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 硬核之声 (魔法二连死刑/致命) · 白牛清汁10%单减(MT)", "[H1] P1 Hardcore (Magical TB/Lethal, 2 hits) - Taurochole (MT)")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1", "p1_45951_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 硬核之声 (魔法二连死刑/致命) · 白牛清汁10%单减(ST)", "[H2] P1 Hardcore (Magical TB/Lethal, 2 hits) - Taurochole (ST)")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();
    }
}
