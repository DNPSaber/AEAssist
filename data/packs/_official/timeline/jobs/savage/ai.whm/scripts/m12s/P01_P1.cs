using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M12S.WhiteMage;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 20000);
        plan.AllowBurstWindow("p1", 125000, 140000);

        plan.OnMechanic("p1_46295_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 补天之手 (Raidwide/Magical/Lethal) · 节制（H1轴）", "[H1] The Fixer (Magical Raidwide / Lethal) - Temperance (H1 rotation)")
            .UseCommand("mit.party.temperance")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1_46230_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 致命灾变 (TankBuster/Magical/High) · 神祝祷→mt", "[H1] Mortal Slayer (Magical TankBuster / High) - Divine Benison -> mt")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1_46230_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 致命灾变 (TankBuster/Magical/High) · 神祝祷→st", "[H2] Mortal Slayer (Magical TankBuster / High) - Divine Benison -> st")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1_46232_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 致命灾变 (TankBuster/Magical/Lethal) · 水流幕→mt", "[H1] Mortal Slayer (Magical TankBuster / Lethal) - Aquaveil -> mt")
            .UseCommand("mit.ally.aquaveil", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1_46232_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 致命灾变 (TankBuster/Magical/Lethal) · 水流幕→st", "[H2] Mortal Slayer (Magical TankBuster / Lethal) - Aquaveil -> st")
            .UseCommand("mit.ally.aquaveil", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1_46254_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 细胞轰炸 (Raidwide/Magical/Lethal) · 礼仪之铃（H2轴）", "[H2] Fourth-wall Fusion (Magical Raidwide / Lethal) - Liturgy of the Bell (H2 rotation)")
            .Run(TryCastLiturgy);
        plan.OnMechanic("p1_46294_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 脏腑爆裂 (TankBuster/Magical/Lethal) · 神祝祷→mt", "[H1] Visceral Burst (Magical TankBuster / Lethal) - Divine Benison -> mt")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1_46294_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 脏腑爆裂 (TankBuster/Magical/Lethal) · 神祝祷→st", "[H2] Visceral Burst (Magical TankBuster / Lethal) - Divine Benison -> st")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1_46295_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 补天之手 (Raidwide/Magical/Lethal) · 全大赦（H1轴）", "[H1] The Fixer (Magical Raidwide / Lethal) - Plenary Indulgence (H1 rotation)")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1_46260_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 细胞爆炸 (TankBuster/Magical/High) · 水流幕→boss_target", "[H1] Dramatic Lysis (Magical TankBuster / High) - Aquaveil -> boss_target")
            .UseCommand("mit.ally.aquaveil", "target", TimelineValue.FromUtf8String("boss_target"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1_46260_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 细胞爆炸 (TankBuster/Magical/High) · 水流幕→boss_target", "[H2] Dramatic Lysis (Magical TankBuster / High) - Aquaveil -> boss_target")
            .UseCommand("mit.ally.aquaveil", "target", TimelineValue.FromUtf8String("boss_target"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1_46260_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 细胞爆炸 (TankBuster/Magical/High) · 神祝祷→boss_target", "[H1] Dramatic Lysis (Magical TankBuster / High) - Divine Benison -> boss_target")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("boss_target"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1_46260_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 细胞爆炸 (TankBuster/Magical/High) · 神祝祷→boss_target", "[H2] Dramatic Lysis (Magical TankBuster / High) - Divine Benison -> boss_target")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("boss_target"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1_47558_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 溅血 (Raidwide/Magical/High) · 全大赦（H2轴）", "[H2] Splattershed (Magical Raidwide / High) - Plenary Indulgence (H2 rotation)")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd();
    }

    private static void TryCastLiturgy(in CombatFrame frame, ITimelineJobContext ctx)
    {
        ctx.InvokeCommand("mit.party.liturgy");
    }
}
