using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M9S.Paladin;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 20000);

        plan.OnMechanic("p1", "p1_45956_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 魅亡之音 (魔法全屏/高伤) · 雪仇团减", "[MT] P1 Killer Voice (Magical Raidwide/High) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1", "p1_45955_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 粗暴之雨 (魔法多段/中伤) · 雪仇团减", "[ST] P1 Brutal Rain (Magical MultiHit/Med, 3 hits) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1", "p1_45926_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 施虐的尖啸 (魔法全屏/高伤) · 神圣幕帘团盾", "[MT] P1 Sadistic Screech (Magical Raidwide/High) - Divine Veil (party shield)")
            .UseCommand("mit.party.divine_veil")
            .RetryUntilWindowEnd()
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1", "p1_45955_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 粗暴之雨 (魔法多段/中伤) · 神圣幕帘团盾", "[ST] P1 Brutal Rain (Magical MultiHit/Med, 3 hits) - Divine Veil (party shield)")
            .UseCommand("mit.party.divine_veil")
            .RetryUntilWindowEnd()
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1", "p1_45951_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 硬核之声 (魔法二连死刑/致命) · 极致防御（可选神圣领域）", "[MT] P1 Hardcore (Magical TB/Lethal, 2 hits) - Guardian (optional Hallowed Ground)")
            .UseCommand("mit.self.sentinel")
            .RetryUntilWindowEnd()
            .Confirm("sentinel", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1", "p1_45951_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 硬核之声 (魔法二连死刑/致命) · 圣盾阵叠减", "[MT] P1 Hardcore (Magical TB/Lethal, 2 hits) - Holy Sheltron")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1", "p1_45951_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 硬核之声 (魔法二连死刑/致命) · 极致防御（可选神圣领域）", "[ST] P1 Hardcore (Magical TB/Lethal, 2 hits) - Guardian (optional Hallowed Ground)")
            .UseCommand("mit.self.sentinel")
            .RetryUntilWindowEnd()
            .Confirm("sentinel", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1", "p1_45951_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 硬核之声 (魔法二连死刑/致命) · 圣盾阵叠减", "[ST] P1 Hardcore (Magical TB/Lethal, 2 hits) - Holy Sheltron")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();
    }
}
