using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M12S.DarkKnight;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 20000);
        plan.AllowBurstWindow("p1", 65000, 73000);
        plan.AllowBurstWindow("p1", 125000, 140000);
        plan.AllowBurstWindow("p1", 185000, 193000);

        plan.OnMechanic("p1_46295_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 补天之手 (Raidwide/Magical/Lethal) · 暗黑布道团减（MT轴）", "[MT] The Fixer (Magical Raidwide / Lethal) - Dark Missionary (MT rotation)")
            .UseCommand("mit.party.dark_missionary")
            .RetryUntilWindowEnd()
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_46295_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 补天之手 (Raidwide/Magical/Lethal) · 雪仇团减（MT轴）", "[MT] The Fixer (Magical Raidwide / Lethal) - Reprisal (MT rotation)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_46230_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 致命灾变 (TankBuster/Magical/High) · 铁壁覆罩致命灾变三连", "[MT] Mortal Slayer (Magical TankBuster / High) - Rampart across Mortal Slayer 3-hit combo")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_46230_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 致命灾变 (TankBuster/Magical/High) · 铁壁覆罩致命灾变三连", "[ST] Mortal Slayer (Magical TankBuster / High) - Rampart across Mortal Slayer 3-hit combo")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_46230_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 致命灾变 (TankBuster/Magical/High) · 弃明投暗魔法减伤", "[MT] Mortal Slayer (Magical TankBuster / High) - Dark Mind (magic mit)")
            .UseCommand("mit.self.dark_mind")
            .RetryUntilWindowEnd()
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_46230_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 致命灾变 (TankBuster/Magical/High) · 弃明投暗魔法减伤", "[ST] Mortal Slayer (Magical TankBuster / High) - Dark Mind (magic mit)")
            .UseCommand("mit.self.dark_mind")
            .RetryUntilWindowEnd()
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_46230_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 致命灾变 (TankBuster/Magical/High) · 献奉支援搭档坦", "[MT] Mortal Slayer (Magical TankBuster / High) - Oblation (co-tank)")
            .UseCommand("mit.ally.oblation", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd()
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_46230_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 致命灾变 (TankBuster/Magical/High) · 献奉支援搭档坦", "[ST] Mortal Slayer (Magical TankBuster / High) - Oblation (co-tank)")
            .UseCommand("mit.ally.oblation", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd()
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_46232_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 致命灾变 (TankBuster/Magical/Lethal) · 至黑之夜短减覆盖末段", "[MT] Mortal Slayer (Magical TankBuster / Lethal) - The Blackest Night (short mit)")
            .UseCommand("mit.self.blackest_night")
            .RetryUntilWindowEnd()
            .Confirm("the-blackest-night", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_46232_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 致命灾变 (TankBuster/Magical/Lethal) · 至黑之夜短减覆盖末段", "[ST] Mortal Slayer (Magical TankBuster / Lethal) - The Blackest Night (short mit)")
            .UseCommand("mit.self.blackest_night")
            .RetryUntilWindowEnd()
            .Confirm("the-blackest-night", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_46254_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 细胞轰炸 (Raidwide/Magical/Lethal) · 暗黑布道团减（ST轴）", "[ST] Fourth-wall Fusion (Magical Raidwide / Lethal) - Dark Missionary (ST rotation)")
            .UseCommand("mit.party.dark_missionary")
            .RetryUntilWindowEnd()
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_46254_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 细胞轰炸 (Raidwide/Magical/Lethal) · 雪仇团减（ST轴）", "[ST] Fourth-wall Fusion (Magical Raidwide / Lethal) - Reprisal (ST rotation)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_46294_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 脏腑爆裂 (TankBuster/Magical/Lethal) · 暗影卫大减（双T同时点名，可选行尸走肉）", "[MT] Visceral Burst (Magical TankBuster / Lethal) - Shadowed Vigil (dual-tank TB; optional Living Dead)")
            .UseCommand("mit.self.shadow_wall")
            .RetryUntilWindowEnd()
            .Confirm("shadow-wall", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_46294_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 脏腑爆裂 (TankBuster/Magical/Lethal) · 暗影卫大减（双T同时点名，可选行尸走肉）", "[ST] Visceral Burst (Magical TankBuster / Lethal) - Shadowed Vigil (dual-tank TB; optional Living Dead)")
            .UseCommand("mit.self.shadow_wall")
            .RetryUntilWindowEnd()
            .Confirm("shadow-wall", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_46295_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 补天之手 (Raidwide/Magical/Lethal) · 暗黑布道团减（MT轴）", "[MT] The Fixer (Magical Raidwide / Lethal) - Dark Missionary (MT rotation)")
            .UseCommand("mit.party.dark_missionary")
            .RetryUntilWindowEnd()
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_46295_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 补天之手 (Raidwide/Magical/Lethal) · 雪仇团减（MT轴）", "[MT] The Fixer (Magical Raidwide / Lethal) - Reprisal (MT rotation)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_46260_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 细胞爆炸 (TankBuster/Magical/High) · 铁壁覆罩细胞爆炸", "[MT] Dramatic Lysis (Magical TankBuster / High) - Rampart (personal mitigation)")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_46260_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 细胞爆炸 (TankBuster/Magical/High) · 铁壁覆罩细胞爆炸", "[ST] Dramatic Lysis (Magical TankBuster / High) - Rampart (personal mitigation)")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_46260_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 细胞爆炸 (TankBuster/Magical/High) · 弃明投暗魔法减伤", "[MT] Dramatic Lysis (Magical TankBuster / High) - Dark Mind (magic mit)")
            .UseCommand("mit.self.dark_mind")
            .RetryUntilWindowEnd()
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_46260_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 细胞爆炸 (TankBuster/Magical/High) · 弃明投暗魔法减伤", "[ST] Dramatic Lysis (Magical TankBuster / High) - Dark Mind (magic mit)")
            .UseCommand("mit.self.dark_mind")
            .RetryUntilWindowEnd()
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_46263_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 细胞变异 (TankBuster/Magical/Low) · 献奉支援搭档坦", "[MT] Roiling Mass (Magical TankBuster / Low) - Oblation (co-tank)")
            .UseCommand("mit.ally.oblation", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd()
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_46263_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 细胞变异 (TankBuster/Magical/Low) · 献奉支援搭档坦", "[ST] Roiling Mass (Magical TankBuster / Low) - Oblation (co-tank)")
            .UseCommand("mit.ally.oblation", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd()
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_46260_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 细胞爆炸 (TankBuster/Magical/High) · 至黑之夜短减", "[MT] Dramatic Lysis (Magical TankBuster / High) - The Blackest Night (short mit)")
            .UseCommand("mit.self.blackest_night")
            .RetryUntilWindowEnd()
            .Confirm("the-blackest-night", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_46260_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 细胞爆炸 (TankBuster/Magical/High) · 至黑之夜短减", "[ST] Dramatic Lysis (Magical TankBuster / High) - The Blackest Night (short mit)")
            .UseCommand("mit.self.blackest_night")
            .RetryUntilWindowEnd()
            .Confirm("the-blackest-night", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_47558_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 溅血 (Raidwide/Magical/High) · 雪仇团减（ST轴）", "[ST] Splattershed (Magical Raidwide / High) - Reprisal (ST rotation)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
    }
}
