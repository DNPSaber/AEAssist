using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M9S.DarkKnight;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 37091, 45091);
        plan.AllowBurstWindow("p3", 97091, 112091);

        plan.OnMechanic("p3", "p3_45955_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 粗暴之雨 (魔法多段/中伤) · 雪仇团减", "[MT] P3 Brutal Rain (Magical MultiHit/Med, 4 hits) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_45935_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 致命的闭幕曲 (魔法全屏/致命) · 雪仇团减", "[ST] P3 Finale Fatale (Magical Raidwide/Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_45938_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 贪欲无厌 (魔法全屏/高伤) · 雪仇团减", "[ST] P3 Insatiable Thirst (Magical Raidwide/High) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_45935_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 致命的闭幕曲 (魔法全屏/致命) · 暗黑布道魔法团减", "[MT] P3 Finale Fatale (Magical Raidwide/Lethal) - Dark Missionary (party magic mitigation)")
            .UseCommand("mit.party.dark_missionary")
            .RetryUntilWindowEnd()
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_45938_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 贪欲无厌 (魔法全屏/高伤) · 暗黑布道魔法团减", "[MT] P3 Insatiable Thirst (Magical Raidwide/High) - Dark Missionary (party magic mitigation)")
            .UseCommand("mit.party.dark_missionary")
            .RetryUntilWindowEnd()
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_45933_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 全场杀伤 (魔法全屏/高伤) · 暗黑布道魔法团减", "[ST] P3 Crowd Kill (Magical Raidwide/High) - Dark Missionary (party magic mitigation)")
            .UseCommand("mit.party.dark_missionary")
            .RetryUntilWindowEnd()
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_45955_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 粗暴之雨 (魔法多段/中伤) · 暗黑布道魔法团减", "[ST] P3 Brutal Rain (Magical MultiHit/Med, 4 hits) - Dark Missionary (party magic mitigation)")
            .UseCommand("mit.party.dark_missionary")
            .RetryUntilWindowEnd()
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_45970_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 以太流失 (魔法死刑/高伤) · 铁壁", "[MT] P3 Aetherletting (Magical TB/High, 2 hits) - Rampart")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_45970_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 以太流失 (魔法死刑/高伤) · 弃明投暗（魔法减伤）", "[MT] P3 Aetherletting (Magical TB/High, 2 hits) - Dark Mind (magic mitigation)")
            .UseCommand("mit.self.dark_mind")
            .RetryUntilWindowEnd()
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_45951_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 硬核之声 (魔法二连死刑/致命) · 暗影卫（可选行尸走肉）", "[MT] P3 Hardcore (Magical TB/Lethal, 2 hits) - Shadowed Vigil (optional Living Dead)")
            .UseCommand("mit.self.shadow_wall")
            .RetryUntilWindowEnd()
            .Confirm("shadow-wall", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_45951_1", TimelineAnchor.Impact, leadMs: 2200, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 硬核之声 (魔法二连死刑/致命) · 献奉", "[MT] P3 Hardcore (Magical TB/Lethal, 2 hits) - Oblation")
            .UseCommand("mit.self.oblation")
            .RetryUntilWindowEnd()
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_45951_1", TimelineAnchor.Impact, leadMs: 1800, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 硬核之声 (魔法二连死刑/致命) · 至黑之夜", "[MT] P3 Hardcore (Magical TB/Lethal, 2 hits) - The Blackest Night")
            .UseCommand("mit.self.blackest_night")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3", "p3_45938_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 贪欲无厌 (魔法全屏/高伤) · 弃明投暗（魔法AOE）", "[MT] P3 Insatiable Thirst (Magical Raidwide/High) - Dark Mind (magic raidwide)")
            .UseCommand("mit.self.dark_mind")
            .RetryUntilWindowEnd()
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_45970_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 以太流失 (魔法死刑/高伤) · 铁壁", "[ST] P3 Aetherletting (Magical TB/High, 2 hits) - Rampart")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_45970_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 以太流失 (魔法死刑/高伤) · 弃明投暗（魔法减伤）", "[ST] P3 Aetherletting (Magical TB/High, 2 hits) - Dark Mind (magic mitigation)")
            .UseCommand("mit.self.dark_mind")
            .RetryUntilWindowEnd()
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_45951_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 硬核之声 (魔法二连死刑/致命) · 暗影卫（可选行尸走肉）", "[ST] P3 Hardcore (Magical TB/Lethal, 2 hits) - Shadowed Vigil (optional Living Dead)")
            .UseCommand("mit.self.shadow_wall")
            .RetryUntilWindowEnd()
            .Confirm("shadow-wall", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_45951_1", TimelineAnchor.Impact, leadMs: 2200, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 硬核之声 (魔法二连死刑/致命) · 献奉", "[ST] P3 Hardcore (Magical TB/Lethal, 2 hits) - Oblation")
            .UseCommand("mit.self.oblation")
            .RetryUntilWindowEnd()
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_45951_1", TimelineAnchor.Impact, leadMs: 1800, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 硬核之声 (魔法二连死刑/致命) · 至黑之夜", "[ST] P3 Hardcore (Magical TB/Lethal, 2 hits) - The Blackest Night")
            .UseCommand("mit.self.blackest_night")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3", "p3_45938_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 贪欲无厌 (魔法全屏/高伤) · 弃明投暗（魔法AOE）", "[ST] P3 Insatiable Thirst (Magical Raidwide/High) - Dark Mind (magic raidwide)")
            .UseCommand("mit.self.dark_mind")
            .RetryUntilWindowEnd()
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);
    }
}
