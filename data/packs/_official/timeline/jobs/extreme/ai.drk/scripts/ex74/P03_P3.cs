using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex74.DarkKnight;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.HoldBurstWindow("p3", 28344, 34163);
        plan.AllowBurstWindow("p3", 34163, 49163);
        plan.AllowBurstWindow("p3", 91778, 99778);
        plan.AllowBurstWindow("p3", 154163, 164075);

        plan.OnMechanic("p3", "p3_45715_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 雷电爆发 (魔法2连死刑/致命) · 至黑之夜", "[MT] P3 Lightning Burst (Magical TB/Lethal, 2 hits) - The Blackest Night")
            .UseCommand("mit.self.blackest_night")
            .RetryUntilWindowEnd()
            .Confirm("the-blackest-night", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_45715_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 雷电爆发 (魔法2连死刑/致命) · 弃明投暗魔法减伤", "[MT] P3 Lightning Burst (Magical TB/Lethal, 2 hits) - Dark Mind (magic)")
            .UseCommand("mit.self.dark_mind")
            .RetryUntilWindowEnd()
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_45715_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 雷电爆发 (魔法2连死刑/致命) · 暗影卫大减", "[MT] P3 Lightning Burst (Magical TB/Lethal, 2 hits) - Shadowed Vigil")
            .UseCommand("mit.self.shadow_wall")
            .RetryUntilWindowEnd()
            .Confirm("shadow-wall", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_45715_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 雷电爆发 (魔法2连死刑/致命) · 至黑之夜", "[ST] P3 Lightning Burst (Magical TB/Lethal, 2 hits) - The Blackest Night")
            .UseCommand("mit.self.blackest_night")
            .RetryUntilWindowEnd()
            .Confirm("the-blackest-night", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_45715_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 雷电爆发 (魔法2连死刑/致命) · 弃明投暗魔法减伤", "[ST] P3 Lightning Burst (Magical TB/Lethal, 2 hits) - Dark Mind (magic)")
            .UseCommand("mit.self.dark_mind")
            .RetryUntilWindowEnd()
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_45715_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 雷电爆发 (魔法2连死刑/致命) · 暗影卫大减", "[ST] P3 Lightning Burst (Magical TB/Lethal, 2 hits) - Shadowed Vigil")
            .UseCommand("mit.self.shadow_wall")
            .RetryUntilWindowEnd()
            .Confirm("shadow-wall", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_45680_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 无控急行 (物理全屏/致命) · 雪仇团减", "[MT] P3 Unlimited Express (Physical Raidwide/Lethal) - Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_45715_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 雷电爆发 (魔法2连死刑/致命) · 至黑之夜", "[MT] P3 Lightning Burst (Magical TB/Lethal, 2 hits) - The Blackest Night")
            .UseCommand("mit.self.blackest_night")
            .RetryUntilWindowEnd()
            .Confirm("the-blackest-night", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_45715_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 雷电爆发 (魔法2连死刑/致命) · 献奉", "[MT] P3 Lightning Burst (Magical TB/Lethal, 2 hits) - Oblation")
            .UseCommand("mit.self.oblation")
            .RetryUntilWindowEnd()
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_45715_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 雷电爆发 (魔法2连死刑/致命) · 铁壁20%减伤", "[MT] P3 Lightning Burst (Magical TB/Lethal, 2 hits) - Rampart")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_45715_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 雷电爆发 (魔法2连死刑/致命) · 至黑之夜", "[ST] P3 Lightning Burst (Magical TB/Lethal, 2 hits) - The Blackest Night")
            .UseCommand("mit.self.blackest_night")
            .RetryUntilWindowEnd()
            .Confirm("the-blackest-night", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_45715_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 雷电爆发 (魔法2连死刑/致命) · 献奉", "[ST] P3 Lightning Burst (Magical TB/Lethal, 2 hits) - Oblation")
            .UseCommand("mit.self.oblation")
            .RetryUntilWindowEnd()
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_45715_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 雷电爆发 (魔法2连死刑/致命) · 铁壁20%减伤", "[ST] P3 Lightning Burst (Magical TB/Lethal, 2 hits) - Rampart")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_45693_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 以太射线 (魔法死刑/轻伤) · 至黑之夜", "[MT] P3 Aetherial Ray (Magical TB/Low) - The Blackest Night")
            .UseCommand("mit.self.blackest_night")
            .RetryUntilWindowEnd()
            .Confirm("the-blackest-night", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_45693_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 以太射线 (魔法死刑/轻伤) · 弃明投暗魔法减伤", "[MT] P3 Aetherial Ray (Magical TB/Low) - Dark Mind (magic)")
            .UseCommand("mit.self.dark_mind")
            .RetryUntilWindowEnd()
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_45693_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 以太射线 (魔法死刑/轻伤) · 至黑之夜", "[ST] P3 Aetherial Ray (Magical TB/Low) - The Blackest Night")
            .UseCommand("mit.self.blackest_night")
            .RetryUntilWindowEnd()
            .Confirm("the-blackest-night", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_45693_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 以太射线 (魔法死刑/轻伤) · 弃明投暗魔法减伤", "[ST] P3 Aetherial Ray (Magical TB/Low) - Dark Mind (magic)")
            .UseCommand("mit.self.dark_mind")
            .RetryUntilWindowEnd()
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_45645_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 无尽狂奔 (物理全屏/致命) · 雪仇团减", "[ST] P3 Runaway Train (Physical Raidwide/Lethal) - Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_45699_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 冲击波 (魔法全屏/高伤) · 暗黑布道魔法团减", "[MT] P3 Shockwave (Magical Raidwide/High) - Dark Missionary (magic)")
            .UseCommand("mit.party.dark_missionary")
            .RetryUntilWindowEnd()
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_45699_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 冲击波 (魔法全屏/高伤) · 雪仇团减", "[MT] P3 Shockwave (Magical Raidwide/High) - Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_45715_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 雷电爆发 (魔法2连死刑/致命) · 至黑之夜", "[MT] P3 Lightning Burst (Magical TB/Lethal, 2 hits) - The Blackest Night")
            .UseCommand("mit.self.blackest_night")
            .RetryUntilWindowEnd()
            .Confirm("the-blackest-night", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_45715_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 雷电爆发 (魔法2连死刑/致命) · 弃明投暗魔法减伤", "[MT] P3 Lightning Burst (Magical TB/Lethal, 2 hits) - Dark Mind (magic)")
            .UseCommand("mit.self.dark_mind")
            .RetryUntilWindowEnd()
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_45715_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 雷电爆发 (魔法2连死刑/致命) · 暗影卫大减", "[MT] P3 Lightning Burst (Magical TB/Lethal, 2 hits) - Shadowed Vigil")
            .UseCommand("mit.self.shadow_wall")
            .RetryUntilWindowEnd()
            .Confirm("shadow-wall", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_45715_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 雷电爆发 (魔法2连死刑/致命) · 至黑之夜", "[ST] P3 Lightning Burst (Magical TB/Lethal, 2 hits) - The Blackest Night")
            .UseCommand("mit.self.blackest_night")
            .RetryUntilWindowEnd()
            .Confirm("the-blackest-night", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_45715_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 雷电爆发 (魔法2连死刑/致命) · 弃明投暗魔法减伤", "[ST] P3 Lightning Burst (Magical TB/Lethal, 2 hits) - Dark Mind (magic)")
            .UseCommand("mit.self.dark_mind")
            .RetryUntilWindowEnd()
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_45715_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 雷电爆发 (魔法2连死刑/致命) · 暗影卫大减", "[ST] P3 Lightning Burst (Magical TB/Lethal, 2 hits) - Shadowed Vigil")
            .UseCommand("mit.self.shadow_wall")
            .RetryUntilWindowEnd()
            .Confirm("shadow-wall", timeoutMs: 4000, phaseBound: true);
    }
}
