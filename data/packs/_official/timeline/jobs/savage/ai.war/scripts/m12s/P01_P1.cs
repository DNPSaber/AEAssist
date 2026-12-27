using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M12S.Warrior;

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
            .Note("[MT] 补天之手 (Raidwide/Magical/Lethal) · 雪仇团减（MT轴）", "[MT] The Fixer (Magical Raidwide / Lethal) - Reprisal (MT rotation)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_46295_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 补天之手 (Raidwide/Magical/Lethal) · 摆脱团减（MT轴）", "[MT] The Fixer (Magical Raidwide / Lethal) - Shake It Off (MT rotation)")
            .UseCommand("mit.party.shake_it_off")
            .RetryUntilWindowEnd()
            .Confirm("shake-it-off", timeoutMs: 4000, phaseBound: true);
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
        plan.OnMechanic("p1_46232_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 致命灾变 (TankBuster/Magical/Lethal) · 原初的血气短减覆盖末段", "[MT] Mortal Slayer (Magical TankBuster / Lethal) - Bloodwhetting (short mit)")
            .UseCommand("mit.self.bloodwhetting")
            .RetryUntilWindowEnd()
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_46232_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 致命灾变 (TankBuster/Magical/Lethal) · 原初的血气短减覆盖末段", "[ST] Mortal Slayer (Magical TankBuster / Lethal) - Bloodwhetting (short mit)")
            .UseCommand("mit.self.bloodwhetting")
            .RetryUntilWindowEnd()
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_46254_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 细胞轰炸 (Raidwide/Magical/Lethal) · 雪仇团减（ST轴）", "[ST] Fourth-wall Fusion (Magical Raidwide / Lethal) - Reprisal (ST rotation)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_46254_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 细胞轰炸 (Raidwide/Magical/Lethal) · 摆脱团减（ST轴）", "[ST] Fourth-wall Fusion (Magical Raidwide / Lethal) - Shake It Off (ST rotation)")
            .UseCommand("mit.party.shake_it_off")
            .RetryUntilWindowEnd()
            .Confirm("shake-it-off", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_46294_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 脏腑爆裂 (TankBuster/Magical/Lethal) · 复仇大减（双T同时点名，可选死斗）", "[MT] Visceral Burst (Magical TankBuster / Lethal) - Damnation (dual-tank TB; optional Holmgang)")
            .UseCommand("mit.self.vengeance")
            .RetryUntilWindowEnd()
            .Confirm("vengeance", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_46294_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 脏腑爆裂 (TankBuster/Magical/Lethal) · 复仇大减（双T同时点名，可选死斗）", "[ST] Visceral Burst (Magical TankBuster / Lethal) - Damnation (dual-tank TB; optional Holmgang)")
            .UseCommand("mit.self.vengeance")
            .RetryUntilWindowEnd()
            .Confirm("vengeance", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_46295_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 补天之手 (Raidwide/Magical/Lethal) · 雪仇团减（MT轴）", "[MT] The Fixer (Magical Raidwide / Lethal) - Reprisal (MT rotation)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_46295_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 补天之手 (Raidwide/Magical/Lethal) · 摆脱团减（MT轴）", "[MT] The Fixer (Magical Raidwide / Lethal) - Shake It Off (MT rotation)")
            .UseCommand("mit.party.shake_it_off")
            .RetryUntilWindowEnd()
            .Confirm("shake-it-off", timeoutMs: 4000, phaseBound: true);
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
        plan.OnMechanic("p1_46260_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 细胞爆炸 (TankBuster/Magical/High) · 原初的血气短减", "[MT] Dramatic Lysis (Magical TankBuster / High) - Bloodwhetting (short mit)")
            .UseCommand("mit.self.bloodwhetting")
            .RetryUntilWindowEnd()
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_46260_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 细胞爆炸 (TankBuster/Magical/High) · 原初的血气短减", "[ST] Dramatic Lysis (Magical TankBuster / High) - Bloodwhetting (short mit)")
            .UseCommand("mit.self.bloodwhetting")
            .RetryUntilWindowEnd()
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_47558_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 溅血 (Raidwide/Magical/High) · 雪仇团减（ST轴）", "[ST] Splattershed (Magical Raidwide / High) - Reprisal (ST rotation)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
    }
}
